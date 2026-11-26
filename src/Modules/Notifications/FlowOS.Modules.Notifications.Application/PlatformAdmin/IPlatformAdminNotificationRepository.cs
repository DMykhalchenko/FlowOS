// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.PlatformAdmin;

/// <summary>
/// One (studio, channel, failure code) group, currently failed, for #5988's cross-tenant operability view.
/// Carries no recipient and no template — a queue-list count, never a subject (ADR-0022 §2: "not audited:
/// queue lists that carry no personal data").
/// </summary>
public sealed record NotificationFailureGroup(
    Guid TenantId, NotificationChannel Channel, string FailureCode, int Count, DateTimeOffset LastFailedAtUtc);

/// <summary>
/// The cross-tenant read behind <c>/platform/notifications</c>'s failure section.
/// <see cref="CrossTenantReadAttribute"/> keeps it reachable only from an <c>Application.PlatformAdmin</c>
/// namespace (ADR-0022 §3) — even though this one method needs no operator context, the read itself spans
/// every tenant's <see cref="Domain.Entities.NotificationRequest"/> rows with no <c>TenantId</c> predicate.
/// </summary>
/// <summary>Final outcomes of the window: requests delivered, and requests that failed with no further attempt coming.</summary>
public sealed record NotificationDeliveryOutcomes(int Delivered, int FailedFinally)
{
    /// <summary>Null when nothing was delivered or failed: no traffic is not a 100 % share, it is no figure (unknown is not zero).</summary>
    public decimal? DeliveredShare => Delivered + FailedFinally is var all and > 0 ? (decimal)Delivered / all : null;
}

[CrossTenantRead]
public interface IPlatformAdminNotificationRepository
{
    /// <summary>
    /// Rows currently <c>Failed</c> (a later successful retry moves a row to <c>Sent</c> and drops it here —
    /// see <see cref="Domain.Entities.NotificationRequest.MarkSent"/>), grouped by studio, channel and
    /// failure code, within the window. No cap: the operator page bounds itself by window, not by row count,
    /// the same choice the metrics page's current-state counts make.
    /// </summary>
    Task<IReadOnlyList<NotificationFailureGroup>> ListFailureGroupsAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>Counts only, studio-less requests included (DEC-366) — the share is about the platform's delivery, not a studio's board.</summary>
    Task<NotificationDeliveryOutcomes> CountDeliveryOutcomesAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);
}
