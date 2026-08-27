// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Scheduling;

// #4377 — DEC-031/DEC-032 (scheduling-booking-blueprint.md): "LinkedActorId is set only with the
// practitioner's consent (accepting a StudioCollaboration)". AcceptCollaborationHandler
// (Practitioner.Application) only ever touched IStudioCollaborationRepository — it never created or
// linked the StudioInstructor roster row that consent is supposed to produce, so an accepted teacher was
// never selectable on the host's create-class form.
//
// This lives in the Web layer because Web is the composition root: Practitioner must not reference
// Scheduling (AGENTS.md). Unlike TrustLedger.AppendActEntry (inv 3, TrustLedgerGuardTests), there is no
// participant-initiated-only invariant on StudioInstructor — it is a roster entity, not a trust mutator —
// so an ordinary IOutboxEventHandler is the right shape here, mirroring OccurrenceSealedMasteryHandler's
// own cross-module composition rather than TrustEligibilityLedgerComposer's direct-call one (#4378).
//
// The resolve-or-create shape below mirrors ClaimSlotHandler's OWN existing "find a roster row already
// linked to this actor, else create+link it, one SaveChanges" pattern (same repository, same invariant:
// DEC-032 consent) instead of composing two separately-committed Application calls — that avoided a real
// bug a first draft had: a crash between a Create commit and a Link commit would have left a permanently
// orphaned, unlinked, undeletable duplicate row that redelivery could not detect (StudioInstructor has no
// delete command). One aggregate, one SaveChanges: either both the row and its link exist, or neither does.
public sealed class CollaborationActivatedInstructorRosterHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CollaborationActivatedInstructorRosterHandler> _logger;

    public CollaborationActivatedInstructorRosterHandler(
        IServiceScopeFactory scopeFactory,
        ILogger<CollaborationActivatedInstructorRosterHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Practitioner.Domain.Events.CollaborationActivated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<CollaborationActivatedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.collaboration_activated_unreadable");

        using var scope = _scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;

        var instructors = sp.GetRequiredService<IStudioInstructorRepository>();

        // Idempotency, scoped by actor+tenant like ClaimSlotHandler's own check — a redelivered message
        // must not create a second roster row for the same actor, and a practitioner already linked in
        // ANOTHER tenant must still get their own row here. Stays first: it covers both the targeted and
        // untargeted paths below, since either one ends with this same actor linked in this tenant.
        var linkedElsewhere = await instructors.GetByLinkedActorIdsAsync([payload.PractitionerActorId], cancellationToken).ConfigureAwait(false);
        if (linkedElsewhere.Any(i => i.TenantId == payload.TenantId))
        {
            _logger.LogDebug(
                "Actor {ActorId} already has a StudioInstructor row in tenant {TenantId}; skipping.",
                payload.PractitionerActorId.Value, payload.TenantId.Value);
            return;
        }

        // #4456 — a host designated an existing, unlinked placeholder row at invite time: claim it
        // instead of creating a duplicate. Falls through to the create-new path below (not a return)
        // whenever the designation can no longer be honoured — a vanished/already-claimed placeholder is
        // not a reason to fail the whole message, and the actor still needs a roster row either way.
        if (payload.TargetStudioInstructorId is { } targetId)
        {
            var target = await instructors.FindAsync(new StudioInstructorId(targetId), payload.TenantId, cancellationToken).ConfigureAwait(false);

            if (target is null)
            {
                _logger.LogWarning(
                    "CollaborationActivated for actor {ActorId} in tenant {TenantId} designated StudioInstructor {TargetId}, which no longer exists; creating a new row instead.",
                    payload.PractitionerActorId.Value, payload.TenantId.Value, targetId);
            }
            else if (target.LinkedActorId is { } linkedActorId && linkedActorId != payload.PractitionerActorId)
            {
                // Someone else already claimed this placeholder — never overwrite another practitioner's
                // link. Fall through and give THIS actor their own row.
                _logger.LogWarning(
                    "CollaborationActivated for actor {ActorId} in tenant {TenantId} designated StudioInstructor {TargetId}, already linked to a different actor; creating a new row instead.",
                    payload.PractitionerActorId.Value, payload.TenantId.Value, targetId);
            }
            else if (target.LinkedActorId == payload.PractitionerActorId)
            {
                // Exact-duplicate redelivery of an already-applied targeted link. In practice the
                // linkedElsewhere check above already caught this; stated explicitly so this branch is
                // self-contained rather than relying on evaluation order above it.
                return;
            }
            else
            {
                var linkHandler = sp.GetRequiredService<LinkInstructorActorHandler>();
                var raced = false;

                try
                {
                    await linkHandler.HandleAsync(
                        new LinkInstructorActorCommand(payload.TenantId, target.Id, payload.PractitionerActorId),
                        cancellationToken).ConfigureAwait(false);
                }
                // Unfiltered, matching this handler's own class-level guarantee ("never throws back into
                // the outbox drain") rather than naming just the one domain code expected here — the
                // architecture suite's DomainRejectionGuardTests requires exactly this shape for any Web
                // surface that filters on a specific code elsewhere, and a background consumer that leaks
                // any InvalidOperationException abandons the whole outbox message needlessly.
                catch (InvalidOperationException ex)
                {
                    // The expected race: a concurrent delivery for the same target got there first. If it
                    // landed on THIS actor, the outcome is identical to what this delivery was trying to
                    // do — treat as success. If it landed on someone else, or the failure was something
                    // else entirely, this actor still needs a row — fall through and create one.
                    var settled = await instructors.FindAsync(target.Id, payload.TenantId, cancellationToken).ConfigureAwait(false);
                    if (settled?.LinkedActorId == payload.PractitionerActorId)
                        return;

                    raced = true;
                    _logger.LogWarning(
                        ex, "CollaborationActivated for actor {ActorId} in tenant {TenantId} could not link StudioInstructor {TargetId}; creating a new row instead.",
                        payload.PractitionerActorId.Value, payload.TenantId.Value, targetId);
                }

                if (!raced)
                    return; // linked successfully — nothing left to do.
            }
        }

        // No status filter — FindByActorAsync, not GetByActorIdsAsync's Active-only query. Consent
        // already happened (StudioCollaboration.Accept()); a profile that is Suspended/Deleted by the
        // time the outbox drains must still get named, not silently and permanently skipped.
        var profile = await sp.GetRequiredService<IPractitionerProfileRepository>()
            .FindByActorAsync(payload.PractitionerActorId, cancellationToken)
            .ConfigureAwait(false);
        if (profile is null)
        {
            // No practitioner profile to name the roster row after — nothing sane to create. This should
            // not happen (a collaboration's PractitionerActorId always names a real profile), but a
            // background consumer must fail closed rather than create a blank/garbage roster entry.
            _logger.LogWarning(
                "CollaborationActivated for actor {ActorId} in tenant {TenantId} has no practitioner profile; roster entry not created.",
                payload.PractitionerActorId.Value, payload.TenantId.Value);
            return;
        }

        // StudioInstructor caps DisplayName at 120 chars; PractitionerProfile allows up to 200 (DB
        // column) with no matching domain cap. Truncating here — rather than letting Create throw and
        // the outbox retry-then-abandon the message forever — is the composer's own responsibility: the
        // two modules' limits disagree and neither module can be trusted to know about the other's.
        var displayName = profile.DisplayName.Length > 120 ? profile.DisplayName[..120] : profile.DisplayName;

        var instructor = StudioInstructor.Create(payload.TenantId, displayName);
        instructor.LinkActor(payload.PractitionerActorId);
        await instructors.AddAsync(instructor, cancellationToken).ConfigureAwait(false);
        await instructors.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed record CollaborationActivatedPayload(TenantId TenantId, PlatformActorId PractitionerActorId, Guid? TargetStudioInstructorId);
}
