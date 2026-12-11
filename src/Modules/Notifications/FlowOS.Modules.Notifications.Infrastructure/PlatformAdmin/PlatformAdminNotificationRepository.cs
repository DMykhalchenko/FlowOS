// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;

public sealed class PlatformAdminNotificationRepository : IPlatformAdminNotificationRepository
{
    private readonly NotificationsDbContext _context;

    public PlatformAdminNotificationRepository(NotificationsDbContext context) => _context = context;

    public async Task<IReadOnlyList<NotificationFailureGroup>> ListFailureGroupsAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        // No TenantId predicate — this is the cross-tenant read itself (ADR-0022 §3). Status == Failed is
        // the CURRENT state: a row that later succeeds moves to Sent and drops out (MarkSent clears
        // FailureCode), so this never double-counts a retried-then-delivered request.
        var rows = await _context.Notifications
            .Where(n => n.Status == NotificationDeliveryStatus.Failed
                && n.FailedAtUtc != null && n.FailedAtUtc >= fromUtc && n.FailedAtUtc <= toUtc
                // DEC-366: this board groups failures per STUDIO. A request with no studio belongs to its recipient, not to a studio's board, so it
                // stays off it by design (decided in slice (c) of the studio-less notifications chain, #7956) and must not take the board down.
                && n.TenantIdOrNull != null)
            .GroupBy(n => new { n.TenantIdOrNull, n.Channel, n.FailureCode })
            .Select(g => new
            {
                g.Key.TenantIdOrNull,
                g.Key.Channel,
                FailureCode = g.Key.FailureCode!,
                Count = g.Count(),
                LastFailedAtUtc = g.Max(n => n.FailedAtUtc!.Value),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Select(r => new NotificationFailureGroup(
                r.TenantIdOrNull!.Value.Value, r.Channel, r.FailureCode, r.Count, r.LastFailedAtUtc))
            .ToList();
    }

    public async Task<NotificationDeliveryOutcomes> CountDeliveryOutcomesAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        var delivered = await _context.Notifications
            .CountAsync(n => n.Status == NotificationDeliveryStatus.Sent
                && n.DeliveredAtUtc != null && n.DeliveredAtUtc >= fromUtc && n.DeliveredAtUtc <= toUtc, cancellationToken)
            .ConfigureAwait(false);

        // A failure with a retry coming is not an outcome yet (#3672: Status == Failed alone cannot say whether another attempt is coming).
        var failed = await _context.Notifications
            .CountAsync(n => n.Status == NotificationDeliveryStatus.Failed && !n.WillRetry
                && n.FailedAtUtc != null && n.FailedAtUtc >= fromUtc && n.FailedAtUtc <= toUtc, cancellationToken)
            .ConfigureAwait(false);

        return new NotificationDeliveryOutcomes(delivered, failed);
    }

    public async Task<IReadOnlyList<UndeliveredNotification>> ListUndeliveredAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, int limit, CancellationToken cancellationToken)
    {
        var erased = NotificationRequest.ErasedRecipientPrefix;
        var rows = await _context.Notifications
            .AsNoTracking()
            .Where(n => n.Status == NotificationDeliveryStatus.Failed
                && n.DiscardedAtUtc == null
                && n.FailedAtUtc != null && n.FailedAtUtc >= fromUtc && n.FailedAtUtc <= toUtc
                && !n.RecipientRef.StartsWith(erased))
            .OrderByDescending(n => n.FailedAtUtc)
            .ThenBy(n => n.Id)
            .Take(limit)
            .Select(n => new { n.Id, n.TenantIdOrNull, n.Channel, n.TemplateKey, n.RecipientRef, FailureCode = n.FailureCode!, FailedAtUtc = n.FailedAtUtc!.Value, n.RetryCount, n.WillRetry })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Select(r => new UndeliveredNotification(
                r.Id.Value, r.TenantIdOrNull?.Value, r.Channel, r.TemplateKey, r.RecipientRef,
                r.FailureCode, r.FailedAtUtc, r.RetryCount, r.WillRetry))
            .ToList();
    }

    public Task<NotificationRequest?> FindForOperatorAsync(NotificationId id, CancellationToken cancellationToken)
        => _context.Notifications.FirstOrDefaultAsync(n => n.Id == id, cancellationToken);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            // ux_notification_requests_pending_correlation: a newer request for the same recipient, key and channel is already
            // waiting to go, so this failed one must not be put back beside it.
            throw new InvalidOperationException("notification.duplicate_request", ex);
        }
    }

    public async Task<ProviderActivity> GetChannelActivityAsync(
        NotificationChannel channel, DateTimeOffset failuresSinceUtc, CancellationToken cancellationToken)
    {
        var ofChannel = _context.Notifications.AsNoTracking().Where(n => n.Channel == channel);

        var lastDelivered = await ofChannel.MaxAsync(n => n.DeliveredAtUtc, cancellationToken).ConfigureAwait(false);
        var lastFailed = await ofChannel.Where(n => n.Status == NotificationDeliveryStatus.Failed && !n.WillRetry)
            .MaxAsync(n => n.FailedAtUtc, cancellationToken).ConfigureAwait(false);
        var failures = await ofChannel
            .CountAsync(n => n.Status == NotificationDeliveryStatus.Failed && !n.WillRetry && n.FailedAtUtc >= failuresSinceUtc, cancellationToken)
            .ConfigureAwait(false);

        return new ProviderActivity(lastDelivered > lastFailed || lastFailed is null ? lastDelivered : lastFailed, failures);
    }

    public async Task<IReadOnlyList<ChannelWeek>> CountChannelWeekAsync(
        IReadOnlyCollection<NotificationChannel> channels, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        var requested = _context.Notifications.AsNoTracking()
            .Where(n => channels.Contains(n.Channel) && n.RequestedAtUtc >= fromUtc && n.RequestedAtUtc <= toUtc);

        // order-free: a set of per-channel counts the caller folds into one card per channel
        var counts = await requested
            .GroupBy(n => n.Channel)
            .Select(g => new { Channel = g.Key, Requested = g.Count(), Delivered = g.Count(n => n.Status == NotificationDeliveryStatus.Sent), FailedFinally = g.Count(n => n.Status == NotificationDeliveryStatus.Failed && !n.WillRetry) })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // order-free: the top code per channel is chosen below, after the read
        var codes = await requested
            .Where(n => n.Status == NotificationDeliveryStatus.Failed && !n.WillRetry && n.FailureCode != null)
            .GroupBy(n => new { n.Channel, n.FailureCode })
            .Select(g => new { g.Key.Channel, Code = g.Key.FailureCode!, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return channels
            .Select(channel =>
            {
                var c = counts.FirstOrDefault(x => x.Channel == channel);
                var main = codes.Where(x => x.Channel == channel).OrderByDescending(x => x.Count).ThenBy(x => x.Code, StringComparer.Ordinal).FirstOrDefault();
                return new ChannelWeek(channel, c?.Requested ?? 0, c?.Delivered ?? 0, c?.FailedFinally ?? 0, main?.Code);
            })
            .ToList();
    }
}
