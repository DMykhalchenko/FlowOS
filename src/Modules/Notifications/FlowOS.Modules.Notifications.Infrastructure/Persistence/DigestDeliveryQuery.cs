// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class DigestDeliveryQuery : IDigestDeliveryQuery
{
    private readonly NotificationsDbContext _db;

    public DigestDeliveryQuery(NotificationsDbContext db) => _db = db;

    // Digest-flagged notifications on this channel whose batch boundary has passed and which still need a
    // send. Ordered by recipient so the worker can group a person's items together, then oldest-first
    // within the group.
    //
    // #4133 — the Failed arm mirrors INotificationRepository.GetDueForDeliveryAsync's, deliberately and
    // clause for clause. Without it this query selected Requested ONLY, so a row the digest worker had
    // marked Failed/WillRetry: true was never selected again by anything: the retry it promised did not
    // exist. The same three conditions therefore apply here — WillRetry is the dispatcher's own verdict
    // and outranks the counter (#3862), and the counter caps the loop.
    public async Task<IReadOnlyList<NotificationRequest>> GetDueAsync(
        NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken cancellationToken)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        return await _db.Notifications
            .Where(n => n.Channel == channel
                && n.IsDigest
                && n.DeferUntilUtc != null
                && n.DeferUntilUtc <= nowUtc
                && (n.Status == NotificationDeliveryStatus.Requested
                    || (n.Status == NotificationDeliveryStatus.Failed && n.WillRetry && n.RetryCount < maxRetryCount)))
            .OrderBy(n => n.RecipientRef).ThenBy(n => n.RequestedAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
