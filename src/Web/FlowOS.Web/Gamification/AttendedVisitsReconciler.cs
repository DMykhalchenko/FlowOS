// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Gamification;

/// <summary>
/// #7398 (DEC-248 item 8) — tells Gamification who was present at one sealed class, as the class owner's subjects. In the Web layer because
/// it composes four modules none of which may reference another: Attendance (who was present), Scheduling (whose class it is and when it was
/// held), CRM (a studio's client behind a platform actor) and Gamification (the ledger and the rules).
/// </summary>
/// <remarks>
/// <para><b>The owner is the slot's owner</b>, not the occurrence's tenant: a teacher's class held in a studio's hall (DEC-094 hoteling) is
/// the teacher's and counts for the teacher's rules, and a class with no studio (DEC-364) likewise.</para>
/// <para><b>Who is a subject.</b> A studio's class awards the studio's CRM client: a present walk-in with no account is already one (DEC-057
/// surrogate — its subject IS the client id), and a platform actor is mapped through <c>Client.LinkedActorId</c>; an actor the studio has no
/// client for is skipped. A teacher's class awards a platform actor, so a surrogate is skipped (there is no account to give it to). Skipped
/// means not counted, never a throw: an outbox message that throws is retried for ever.</para>
/// <para><b>Presence only</b> (D20-R7, RES-007): a Student part that is Present. Never an issued signal, never the teacher or the host.</para>
/// <para>Every call sends the class's whole present set, so the seal and every later change of presence (a correction, a late self-attest, a
/// walk-in added or removed after the seal) land on the same state whatever order they arrive in.</para>
/// </remarks>
public sealed class AttendedVisitsReconciler
{
    private readonly GetSealedStudentPresenceQueryHandler _presence;
    private readonly IScheduleSlotRepository _slots;
    private readonly IClientRepository _clients;
    private readonly ReconcileAttendedVisitsHandler _reconcile;
    private readonly ILogger<AttendedVisitsReconciler> _logger;

    public AttendedVisitsReconciler(
        GetSealedStudentPresenceQueryHandler presence,
        IScheduleSlotRepository slots,
        IClientRepository clients,
        ReconcileAttendedVisitsHandler reconcile,
        ILogger<AttendedVisitsReconciler> logger)
    {
        _presence = presence;
        _slots = slots;
        _clients = clients;
        _reconcile = reconcile;
        _logger = logger;
    }

    public async Task ReconcileAsync(ActOccurrenceId occurrenceId, CancellationToken cancellationToken)
    {
        if (await ResolveAsync(occurrenceId, cancellationToken).ConfigureAwait(false) is not { } attended)
            return;

        await _reconcile.HandleAsync(
            new ReconcileAttendedVisitsCommand(attended.Owner, attended.OccurrenceId, attended.AttendedAt, attended.Present),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A sealed class as Gamification counts it: its owner, when it was held and its present Students as the owner's subjects. Null when
    /// it is not sealed, its slot is gone or it has no owner. Shared with the history replay (#10291, DEC-404) so a past class is mapped
    /// exactly as a live one is.
    /// </summary>
    public async Task<AttendedClass?> ResolveAsync(ActOccurrenceId occurrenceId, CancellationToken cancellationToken)
    {
        // Null before the seal: presence before the seal is not a visit yet, and the seal reconciles it.
        var presence = await _presence.HandleAsync(new GetSealedStudentPresenceQuery(occurrenceId), cancellationToken).ConfigureAwait(false);
        if (presence is null)
            return null;

        var slot = await _slots.FindByIdAsync(new ScheduleSlotId(presence.SlotId), cancellationToken).ConfigureAwait(false);
        if (slot is null)
        {
            _logger.LogWarning("Occurrence {OccurrenceId} sealed for slot {SlotId}, which no longer exists; no visit recorded.", occurrenceId.Value, presence.SlotId);
            return null;
        }

        var owner = slot.Owner.Kind switch
        {
            SlotOwnerKind.Studio => RewardOwner.Studio(new TenantId(slot.Owner.Id)),
            SlotOwnerKind.Practitioner => RewardOwner.Practitioner(new PlatformActorId(slot.Owner.Id)),
            _ => default,
        };
        if (owner.IsUnowned)
            return null;

        var subjects = new List<GamificationSubject>(presence.Present.Count);
        foreach (var student in presence.Present)
        {
            if (await SubjectOfAsync(owner, student, cancellationToken).ConfigureAwait(false) is { } subject)
                subjects.Add(subject);
        }

        return new AttendedClass(owner, occurrenceId.Value, slot.ScheduledRange.StartUtc, subjects);
    }

    private async Task<GamificationSubject?> SubjectOfAsync(RewardOwner owner, PresentStudent student, CancellationToken cancellationToken)
    {
        if (owner.Kind == RewardOwnerKind.Practitioner)
            return student.IsPlatformRooted && student.Subject != owner.Id ? GamificationSubject.OfActor(new PlatformActorId(student.Subject)) : null;

        if (!student.IsPlatformRooted)
            return GamificationSubject.OfClient(student.Subject);

        var client = await _clients.FindByLinkedActorAsync(new TenantId(owner.Id), new PlatformActorId(student.Subject), cancellationToken).ConfigureAwait(false);
        return client is null ? null : GamificationSubject.OfClient(client.Id.Value);
    }
}
