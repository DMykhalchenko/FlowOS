// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationPreferenceRepository : INotificationPreferenceRepository
{
    private readonly NotificationsDbContext _db;

    public NotificationPreferenceRepository(NotificationsDbContext db) => _db = db;

    public Task<NotificationPreference?> FindAsync(
        TenantId tenantId, string recipientId, string notificationType,
        NotificationChannel channel, CancellationToken cancellationToken)
        => _db.NotificationPreferences.FirstOrDefaultAsync(
            p => p.TenantId == tenantId
                 && p.RecipientId == recipientId
                 && p.NotificationType == notificationType
                 && p.Channel == channel,
            cancellationToken);

    public Task<IReadOnlyList<NotificationPreference>> GetByRecipientAsync(
        TenantId tenantId, string recipientId, CancellationToken cancellationToken)
        => _db.NotificationPreferences
              .Where(p => p.TenantId == tenantId && p.RecipientId == recipientId)
              .ToListAsync(cancellationToken)
              .ContinueWith(t => (IReadOnlyList<NotificationPreference>)t.Result, TaskScheduler.Default);

    public Task<IReadOnlyList<NotificationPreference>> GetByRecipientAcrossTenantsAsync(
        string recipientId, CancellationToken cancellationToken)
        => _db.NotificationPreferences
              .Where(p => p.RecipientId == recipientId)
              .ToListAsync(cancellationToken)
              .ContinueWith(t => (IReadOnlyList<NotificationPreference>)t.Result, TaskScheduler.Default);

    public Task AddAsync(NotificationPreference preference, CancellationToken cancellationToken)
    {
        _db.NotificationPreferences.Add(preference);
        return Task.CompletedTask;
    }

    public Task RemoveRangeAsync(IReadOnlyList<NotificationPreference> preferences, CancellationToken cancellationToken)
    {
        _db.NotificationPreferences.RemoveRange(preferences);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
