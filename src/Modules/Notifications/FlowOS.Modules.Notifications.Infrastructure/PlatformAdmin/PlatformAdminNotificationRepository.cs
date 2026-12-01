// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Notifications.Domain.Entities;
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
}
