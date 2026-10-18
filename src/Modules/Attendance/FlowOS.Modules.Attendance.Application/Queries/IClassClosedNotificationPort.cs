// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Attendance.Application.Queries;

// #3145 — when a class closes (sealed by the host or the #3143 timeout), its participants are prompted to
// the closing form (#3144), where they confirm presence and move trust. Attendance may not reference
// Notifications, so the seal handlers call this port and the Web composition root implements it (#1904 —
// the same shape as ISealedVisitConsumptionPort, #3120).
public interface IClassClosedNotificationPort
{
    // Called AFTER the seal is durable. participantActorIds are the platform-rooted subjects of the
    // occurrence's parts — the people who can act on the closing form. A surrogate/unlinked subject with no
    // account is not among them. The implementation is idempotent per (participant, occurrence): a re-seal
    // or a repeat timeout sweep must not re-notify.
    //
    // slotId is passed (as the sibling ISealedVisitConsumptionPort is, #3120) so the Web implementation can
    // reach the slot's CONFIRMED bookers who never got a part — an auto-opened class that times out (#3142)
    // has no student parts, so a booked-but-never-checked-in student is invisible to participantActorIds yet
    // is exactly who the closing form's JoinBySelfAttest path exists for (#3164). Resolving them is a
    // Booking×CRM composition, so it lives in the Web host, never here.
    //
    // presentActorIds are those parts that are PRESENT. Trust changes only for an event that ended AND had
    // participants (owner ruling 2026-10-02, #6849): a recipient is prompted only when somebody ELSE was
    // present — a teacher alone at their own class has nobody to reflect on, and the form would be a dead end.
    //
    // DEC-366 — tenantId is null for the class of a teacher with no studio: the prompt still goes (a learner of such a class relies on it as in a
    // studio), addressed to people by `actor:` only, with no studio roster to resolve from.
    Task NotifyClosedAsync(
        TenantId? tenantId, Guid occurrenceId, Guid slotId, IReadOnlyList<Guid> participantActorIds,
        IReadOnlyList<Guid> presentActorIds, CancellationToken cancellationToken);
}
