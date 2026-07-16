using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class DigestDeliveryQuery : IDigestDeliveryQuery
{
    private readonly NotificationsDbContext _db;

    public DigestDeliveryQuery(NotificationsDbContext db) => _db = db;

    // Digest-flagged, still-pending notifications on this channel whose batch boundary has passed. Ordered by
    // recipient so the worker can group a person's items together, then oldest-first within the group.
    public async Task<IReadOnlyList<NotificationRequest>> GetDueAsync(
        NotificationChannel channel, int batchSize, CancellationToken cancellationToken)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        return await _db.Notifications
            .Where(n => n.Channel == channel
                && n.IsDigest
                && n.Status == NotificationDeliveryStatus.Requested
                && n.DeferUntilUtc != null
                && n.DeferUntilUtc <= nowUtc)
            .OrderBy(n => n.RecipientRef).ThenBy(n => n.RequestedAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
