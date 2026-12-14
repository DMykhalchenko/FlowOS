// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

// DEC-032: the platform actor's own action (booking) constitutes consent to the tenant link.
// Resolution strategy:
//   1. Find existing Client by (tenant, LinkedActorId) → hand it the account's confirmed phone (#11044: Client.SyncAccountPhone fills a blank
//      one and follows the account to its newest number when the number came from the account; a number the space typed is never touched) →
//      return Id (idempotent re-booking). Saved only when the record changed.
//   2. Find by (tenant, email) → call Link(actorId) → save → return Id (binds pre-existing record).
//      DEC-133 (#5894) — skipped when there is no email (a phone-keyed account, DEC-116 (ruling 3 is DEC-117's)). Matching by
//      phone instead is deliberately NOT done here: the phone handed in may be the unverified account
//      key, and binding a person to a studio's record on an unproven number could give them someone
//      else's history. The cost is a possible second record for a walk-in the studio typed in by phone.
//      #12862 — when that record is linked to a DIFFERENT actor whose account no longer exists (a purged or re-created account),
//      the dead link is released and the record is linked to this person; a live other account still refuses.
//   3. Create new minimal linked Client → save → return Id (first booking on this tenant).
//
// DisplayName/Phone (#5017) are the actor's own StudentProfile/PractitionerProfile.DisplayName and
// confirmed platform phone, resolved by the CALLER (Web composition root) — CRM never reaches into
// Relationships or Identity itself. Step 3 (a brand-new Client) uses both to name and reach the record.
// Step 2 (an existing tenant-local record) passes Phone into Link too (#5503) — Client.Link backfills it
// only when the record has no phone of its own, so a studio-typed number is never overwritten. DisplayName
// is not passed to step 2: the studio's own name for an existing record stays theirs to edit.
public sealed record ResolveOrCreateLinkedClientCommand(
    TenantId TenantId,
    PlatformActorId ActorId,
    // DEC-133 — null for a phone-keyed account with no email; never the phone number or a username.
    string? Email,
    string? DisplayName = null,
    string? Phone = null,
    // DEC-277 D27-S1 — how this person reached the list, recorded only when a NEW client is created (steps 1 and 2
    // above change no origin). Null is «not recorded», never a guess: a caller that does not say leaves the chip empty.
    ClientOrigin? Origin = null);

public sealed class ResolveOrCreateLinkedClientHandler
{
    private readonly IClientRepository _repository;
    private readonly IPlatformActorDirectory? _actors;

    // #12862 — without a directory every existing link is trusted, which is what a caller that never asked for the check gets.
    public ResolveOrCreateLinkedClientHandler(IClientRepository repository, IPlatformActorDirectory? actors = null)
    {
        _repository = repository;
        _actors = actors;
    }

    public async Task<ClientId> HandleAsync(
        ResolveOrCreateLinkedClientCommand command,
        CancellationToken cancellationToken)
    {
        // 1 — already linked in this tenant
        var byActor = await _repository
            .FindByLinkedActorAsync(command.TenantId, command.ActorId, cancellationToken)
            .ConfigureAwait(false);

        if (byActor is not null)
        {
            if (byActor.SyncAccountPhone(command.Phone))
                await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return byActor.Id;
        }

        // 2 — existing tenant-local client with same email (link it with consent)
        var byEmail = string.IsNullOrWhiteSpace(command.Email)
            ? null
            : await _repository
                .FindByEmailAsync(command.TenantId, command.Email, cancellationToken)
                .ConfigureAwait(false);

        if (byEmail is not null)
        {
            // #12862 — a link to an actor whose account is gone is released first; a link to a live other actor still refuses.
            if (byEmail.LinkedActorId is { } other && other != command.ActorId && _actors is not null
                && !await _actors.ExistsAsync(other, cancellationToken).ConfigureAwait(false))
                byEmail.ReleaseLinkToMissingActor();

            byEmail.Link(command.ActorId, command.Phone);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return byEmail.Id;
        }

        // 3 — no record; create a minimal linked client
        var created = Client.CreateLinked(command.TenantId, command.ActorId, command.Email, command.DisplayName, command.Phone, command.Origin);
        await _repository.AddAsync(created, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return created.Id;
    }
}
