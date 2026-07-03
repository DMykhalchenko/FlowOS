using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

public interface INotificationRepository
{
    Task<NotificationRequest?> FindAsync(NotificationId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken cancellationToken);
    // Background delivery sweep — deliberately tenant-unscoped; each returned row carries its own
    // TenantId, which callers must pass explicitly into every downstream call.
    Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken cancellationToken);
    Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken cancellationToken);
    Task AddAsync(NotificationRequest notification, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
