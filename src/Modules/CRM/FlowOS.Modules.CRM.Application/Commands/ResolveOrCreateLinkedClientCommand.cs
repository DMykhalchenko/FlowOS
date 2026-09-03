// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

// DEC-032: the platform actor's own action (booking) constitutes consent to the tenant link.
// Resolution strategy:
//   1. Find existing Client by (tenant, LinkedActorId) → return Id (idempotent re-booking).
//   2. Find by (tenant, email) → call Link(actorId) → save → return Id (binds pre-existing record).
//   3. Create new minimal linked Client → save → return Id (first booking on this tenant).
//
// DisplayName/Phone (#5017) are the actor's own StudentProfile/PractitionerProfile.DisplayName and
// confirmed platform phone, resolved by the CALLER (Web composition root) — CRM never reaches into
// Relationships or Identity itself. Only step 3 (a brand-new Client) uses them; steps 1-2 resolve an
// existing record whose own name/phone are the studio's to edit from here on.
public sealed record ResolveOrCreateLinkedClientCommand(
    TenantId TenantId,
    PlatformActorId ActorId,
    string Email,
    string? DisplayName = null,
    string? Phone = null);

public sealed class ResolveOrCreateLinkedClientHandler
{
    private readonly IClientRepository _repository;

    public ResolveOrCreateLinkedClientHandler(IClientRepository repository) =>
        _repository = repository;

    public async Task<ClientId> HandleAsync(
        ResolveOrCreateLinkedClientCommand command,
        CancellationToken cancellationToken)
    {
        // 1 — already linked in this tenant
        var byActor = await _repository
            .FindByLinkedActorAsync(command.TenantId, command.ActorId, cancellationToken)
            .ConfigureAwait(false);

        if (byActor is not null)
            return byActor.Id;

        // 2 — existing tenant-local client with same email (link it with consent)
        var byEmail = await _repository
            .FindByEmailAsync(command.TenantId, command.Email, cancellationToken)
            .ConfigureAwait(false);

        if (byEmail is not null)
        {
            byEmail.Link(command.ActorId);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return byEmail.Id;
        }

        // 3 — no record; create a minimal linked client
        var created = Client.CreateLinked(command.TenantId, command.ActorId, command.Email, command.DisplayName, command.Phone);
        await _repository.AddAsync(created, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return created.Id;
    }
}
