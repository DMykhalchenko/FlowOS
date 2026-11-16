// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Privacy;

// DEC-303 item 2 (#7556) — the person's account was erased, and the history of every space they belonged to stays but stops naming them:
// each CRM client linked to the account is erased (the name reads as the erased client, «Видалений обліковий запис» on the screens) and the
// card token and the ledger rows billed under the account are anonymised in place. The same fan-out the studio's own per-client erase makes
// (GdprEndpoints), here for every space at once.
//
// Order is the retry: the payer is resolved BEFORE the client is erased (Client.Erase clears the link the resolver reads), and the client
// is erased LAST, so a crash between the steps leaves a client the next delivery still finds — a finished client is no longer listed.
public sealed class ErasePersonClientsHandler(
    IClientRepository clients,
    IPaymentPayerResolver payerResolver,
    EraseStoredPaymentTokensHandler paymentTokens,
    ErasePaymentRecordsForClientHandler paymentRecords,
    EraseClientDataHandler eraseClient)
{
    public async Task<int> HandleAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var linked = await clients.GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        foreach (var client in linked)
        {
            var payer = await payerResolver.ResolveFromCrmClientAsync(client.TenantId, client.Id.Value, cancellationToken).ConfigureAwait(false);
            await paymentTokens.HandleAsync(new EraseStoredPaymentTokensCommand(client.TenantId, payer), cancellationToken).ConfigureAwait(false);
            await paymentRecords.HandleAsync(new ErasePaymentRecordsForClientCommand(client.TenantId, payer), cancellationToken).ConfigureAwait(false);
            await eraseClient.HandleAsync(new EraseClientDataCommand(client.TenantId, client.Id), cancellationToken).ConfigureAwait(false);
        }

        return linked.Count;
    }
}
