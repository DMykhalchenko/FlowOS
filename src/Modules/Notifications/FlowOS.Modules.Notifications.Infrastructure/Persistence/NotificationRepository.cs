using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationRepository : INotificationRepository
{
    private readonly NotificationsDbContext _db;

    public NotificationRepository(NotificationsDbContext db) => _db = db;

    public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.TenantId == tenantId, cancellationToken);

    public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.Notifications
              .Where(n => n.TenantId == tenantId && n.Status == NotificationDeliveryStatus.Requested)
              .ToListAsync(cancellationToken)
              .ContinueWith(t => (IReadOnlyList<NotificationRequest>)t.Result, TaskScheduler.Default);

    public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(
        NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken cancellationToken)
        => _db.Notifications
              .Where(n => n.Channel == channel
                  && (n.Status == NotificationDeliveryStatus.Requested
                      || (n.Status == NotificationDeliveryStatus.Failed && n.RetryCount < maxRetryCount)))
              .OrderBy(n => n.RequestedAtUtc)
              .Take(batchSize)
              .ToListAsync(cancellationToken)
              .ContinueWith(t => (IReadOnlyList<NotificationRequest>)t.Result, TaskScheduler.Default);

    public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.Notifications.CountAsync(n => n.TenantId == tenantId && !n.IsRead, cancellationToken);

    public Task<bool> ExistsForCorrelationAsync(
        TenantId tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken cancellationToken)
        => _db.Notifications.AnyAsync(n =>
            n.TenantId == tenantId
            && n.RecipientRef == recipientRef
            && n.CorrelationKey == correlationKey
            && n.Channel == channel
            && n.TemplateKey == templateKey,
            cancellationToken);

    public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken cancellationToken)
        => _db.Notifications
              .Where(n => n.TenantId == tenantId && !n.IsRead)
              .ExecuteUpdateAsync(s => s
                  .SetProperty(n => n.IsRead, true)
                  .SetProperty(n => n.ReadAtUtc, readAtUtc),
                  cancellationToken);

    public Task AddAsync(NotificationRequest notification, CancellationToken cancellationToken)
    {
        _db.Notifications.Add(notification);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
