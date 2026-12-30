// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Privacy;

// DEC-303 item 2 (#7556) — the person's account was erased, and the history of every space they belonged to stays but stops naming them:
// each CRM client linked to the account is erased (the name reads as the erased client, «Видалений обліковий запис» on the screens) and the
// card token and the ledger rows billed under the account are anonymised in place. The same fan-out the studio's own per-client erase makes
// (GdprEndpoints), here for every space at once.
//
// The children the person added have no account of their own, so their cards go the same way (#13852): the ones marked with the person, and the
// ones still on a membership of theirs (a child added before the mark existed). A child the space itself added is on neither list.
//
// Order is the retry: the payer is resolved BEFORE the client is erased (Client.Erase clears the link the resolver reads), and the client
// is erased LAST, so a crash between the steps leaves a client the next delivery still finds — a finished client is no longer listed.
public sealed class ErasePersonClientsHandler(
    IClientRepository clients,
    IMembershipRepository memberships,
    IPaymentPayerResolver payerResolver,
    EraseStoredPaymentTokensHandler paymentTokens,
    ErasePaymentRecordsForClientHandler paymentRecords,
    EraseClientDataHandler eraseClient)
{
    public async Task<int> HandleAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var linked = await clients.GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        // The children first: they are found through the person's own cards, which stop naming the person below.
        var children = await ChildrenAsync(actorId, linked, cancellationToken).ConfigureAwait(false);
        foreach (var client in children.Concat(linked))
        {
            var payer = await payerResolver.ResolveFromCrmClientAsync(client.TenantId, client.Id.Value, cancellationToken).ConfigureAwait(false);
            await PaymentRecordsEraser.EraseAsync(client.TenantId, payer, client.Id.Value, paymentTokens, paymentRecords, cancellationToken).ConfigureAwait(false);
            await eraseClient.HandleAsync(new EraseClientDataCommand(client.TenantId, client.Id), cancellationToken).ConfigureAwait(false);
        }

        return linked.Count + children.Count;
    }

    private async Task<IReadOnlyList<Client>> ChildrenAsync(PlatformActorId actorId, IReadOnlyList<Client> linked, CancellationToken cancellationToken)
    {
        var found = (await clients.GetByGuardianAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var owned = await memberships
            .GetByClientsAcrossTenantsAsync([.. linked.Select(c => new MembershipClientId(c.Id.Value))], cancellationToken)
            .ConfigureAwait(false);
        foreach (var membership in owned)
        {
            foreach (var member in membership.Members.Where(m => m.IsChild))
            {
                var card = await clients.FindAsync(new ClientId(member.ClientId.Value), membership.TenantId, cancellationToken).ConfigureAwait(false);
                if (card is { IsErased: false, LinkedActorId: null })
                    found.TryAdd(card.Id, card);
            }
        }

        return [.. found.Values.Where(c => c.LinkedActorId is null)];
    }
}
