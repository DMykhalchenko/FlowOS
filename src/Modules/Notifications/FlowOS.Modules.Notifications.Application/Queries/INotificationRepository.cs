using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

public interface INotificationRepository
{
    Task<NotificationRequest?> FindAsync(NotificationId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken cancellationToken);
    Task AddAsync(NotificationRequest notification, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
