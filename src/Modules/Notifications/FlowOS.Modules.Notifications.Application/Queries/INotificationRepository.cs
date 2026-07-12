using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

public interface INotificationRepository
{
    Task<NotificationRequest?> FindAsync(NotificationId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken cancellationToken);

    // The «Сповіщення» cell's window (#2514): every notification REQUESTED in [from, to], any status,
    // newest first. GetPendingAsync above is unbounded by design (the delivery sweep wants everything
    // outstanding) — which was fine for a background worker and wrong for a UI read, where it was the one
    // genuinely unbounded list in the whole /admin/* inventory. The cell reads through this instead.
    Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // Background delivery sweep — deliberately tenant-unscoped; each returned row carries its own
    // TenantId, which callers must pass explicitly into every downstream call.
    Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken cancellationToken);
    Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken cancellationToken);
    // Duplicate-request check: has this exact (recipient, correlation, channel, template) already
    // been requested? Scoped to all four so an unrelated notification reusing the same correlation
    // key (e.g. a different template for the same booking) isn't wrongly treated as a duplicate.
    Task<bool> ExistsForCorrelationAsync(TenantId tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken cancellationToken);
    Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken cancellationToken);
    // Personal "my notifications" surface (#1964) — a recipient can be addressed by more than one
    // RecipientRef scheme (e.g. "actor:<guid>" and a linked "client:<guid>"), so callers pass every
    // ref that identifies them, newest first.
    Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, CancellationToken cancellationToken);
    Task<int> GetUnreadCountByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, CancellationToken cancellationToken);
    Task MarkReadByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken cancellationToken);
    // Persists a newly-created NotificationRequest, returning false (instead of throwing) if it
    // violates the DB's filtered unique index on pending (Requested) correlations — the real guard
    // against two concurrent RequestNotificationCommand calls both passing ExistsForCorrelationAsync
    // before either commits. Keeps EF/Postgres-specific exception handling inside Infrastructure.
    Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
