// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationClientMergeStore : INotificationClientMergeStore
{
    private readonly NotificationsDbContext _db;

    public NotificationClientMergeStore(NotificationsDbContext db) => _db = db;

    // The predicate is NotificationRequest.IsDeliveryInFlight written out, because EF cannot translate the property.
    public async Task<IReadOnlyList<NotificationRequest>> GetUndeliveredByRecipientAsync(
        TenantId tenantId, string recipientRef, int take, CancellationToken cancellationToken)
        => await _db.Notifications
            .Where(n => n.TenantIdOrNull == tenantId && n.RecipientRef == recipientRef
                        && n.Channel != NotificationChannel.InApp
                        && (n.Status == NotificationDeliveryStatus.Requested || (n.Status == NotificationDeliveryStatus.Failed && n.WillRetry)))
            .OrderBy(n => n.RequestedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<bool> HoldsUndeliveredAsync(
        TenantId tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken cancellationToken)
        => _db.Notifications.AnyAsync(
            n => n.TenantIdOrNull == tenantId && n.RecipientRef == recipientRef && n.CorrelationKey == correlationKey && n.Channel == channel && n.TemplateKey == templateKey
                 && (n.Status == NotificationDeliveryStatus.Requested || (n.Status == NotificationDeliveryStatus.Failed && n.WillRetry)),
            cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
