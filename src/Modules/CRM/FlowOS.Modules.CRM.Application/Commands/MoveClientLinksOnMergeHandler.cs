// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Queries;

namespace FlowOS.Modules.CRM.Application.Commands;

// #6091, DEC-137 §4/§6 — this module's IOutboxEventHandler-driven step of the orchestrated,
// re-runnable account merge: every crm.clients row linked to the retired actor id is re-pointed
// to the survivor, per tenant (uq_clients_tenant_linked_actor is a PER-TENANT unique index — the
// retired actor may be linked from more than one tenant's CRM, and each tenant is its own slot).
public sealed class MoveClientLinksOnMergeHandler
{
    private readonly IClientRepository _repository;

    public MoveClientLinksOnMergeHandler(IClientRepository repository) => _repository = repository;

    public async Task HandleAsync(MoveClientLinksOnMergeCommand command, CancellationToken cancellationToken)
    {
        var retiredActorId = PlatformActorId.From(command.RetiredAccountId);
        var retiredClients = await _repository.GetByLinkedActorAcrossTenantsAsync(retiredActorId, cancellationToken)
            .ConfigureAwait(false);
        var children = await _repository.GetByGuardianAcrossTenantsAsync(retiredActorId, cancellationToken).ConfigureAwait(false);
        if (retiredClients.Count == 0 && children.Count == 0)
            return; // Not every merged pair has a CRM link to move — a no-op, not a refusal.

        var survivorActorId = PlatformActorId.From(command.SurvivorAccountId);
        // #13852 — the children follow the person to the account that stays.
        foreach (var child in children)
            child.MoveGuardianOnMerge(survivorActorId);

        var anyMoved = children.Count > 0;
        var anyConflicted = false;

        foreach (var client in retiredClients)
        {
            // DEC-137 §4 lists client links as an unconditional "move", but the unique index (one
            // actor = one client PER TENANT) makes a blind re-point unsafe whenever the survivor
            // already holds their own linked client in this same tenant. Skip that tenant rather
            // than crash on the constraint or silently pick a winner — a redelivery re-tries only
            // the tenants still unresolved, since a moved tenant no longer matches the query above.
            var survivorClient = await _repository.FindByLinkedActorAsync(client.TenantId, survivorActorId, cancellationToken)
                .ConfigureAwait(false);
            if (survivorClient is not null)
            {
                anyConflicted = true;
                continue;
            }

            client.MoveLinkedActorOnMerge(survivorActorId);
            anyMoved = true;
        }

        if (anyMoved)
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (anyConflicted)
            throw new InvalidOperationException("crm.client_link_conflict_on_merge");
    }
}
