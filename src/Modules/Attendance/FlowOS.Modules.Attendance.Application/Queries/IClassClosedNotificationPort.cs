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
    Task NotifyClosedAsync(
        TenantId tenantId, Guid occurrenceId, IReadOnlyList<Guid> participantActorIds, CancellationToken cancellationToken);
}
