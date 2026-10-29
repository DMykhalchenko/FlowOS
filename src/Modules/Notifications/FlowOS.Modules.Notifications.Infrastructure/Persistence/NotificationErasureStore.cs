// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationErasureStore : INotificationErasureStore
{
    private readonly NotificationsDbContext _db;

    public NotificationErasureStore(NotificationsDbContext db) => _db = db;

    // The predicate is NotificationRequest.IsDeliveryInFlight written out, because EF cannot translate the property.
    public async Task<IReadOnlyList<NotificationRequest>> GetErasableByRecipientAsync(
        string recipientRef, int take, CancellationToken cancellationToken)
        => await _db.Notifications
            .Where(n => n.RecipientRef == recipientRef
                        && !(n.Channel != NotificationChannel.InApp
                             && (n.Status == NotificationDeliveryStatus.Requested
                                 || (n.Status == NotificationDeliveryStatus.Failed && n.WillRetry))))
            .OrderBy(n => n.RequestedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    // The parameters column is jsonb behind a value converter, which EF cannot look inside, so the key is read in SQL.
    public async Task<IReadOnlyList<NotificationRequest>> GetBySubjectClientAsync(
        TenantId tenantId, Guid clientId, int take, CancellationToken cancellationToken)
    {
        var tenant = tenantId.Value;
        var subject = clientId.ToString();
        return await _db.Notifications
            .FromSql($"select * from notifications.notification_requests where tenant_id = {tenant} and parameters ->> 'SubjectClientId' ilike {subject} order by requested_at_utc limit {take}")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> DeleteRequestedBeforeAsync(DateTimeOffset cutoffUtc, int take, CancellationToken cancellationToken)
    {
        var ids = await _db.Notifications
            .Where(n => n.RequestedAtUtc < cutoffUtc)
            .OrderBy(n => n.RequestedAtUtc)
            .Select(n => n.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (ids.Count == 0)
            return 0;

        return await _db.Notifications
            .Where(n => ids.Contains(n.Id))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
