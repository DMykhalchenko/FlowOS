// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.PlatformAdmin;

/// <summary>
/// Currently-failed notification deliveries, grouped by studio/channel/failure code, for #5988's operator
/// view. Deliberately no operator context or read-audit entry: every row is a count, never a subject or a
/// recipient (ADR-0022 §2 — same standing as <c>GetStudioStatusCountsQuery</c>).
/// </summary>
public sealed record ListFailedNotificationsForOperatorQuery(DateTimeOffset FromUtc, DateTimeOffset ToUtc);

public sealed class ListFailedNotificationsForOperatorHandler
{
    private readonly IPlatformAdminNotificationRepository _notifications;

    public ListFailedNotificationsForOperatorHandler(IPlatformAdminNotificationRepository notifications)
        => _notifications = notifications;

    public Task<IReadOnlyList<NotificationFailureGroup>> HandleAsync(
        ListFailedNotificationsForOperatorQuery query, CancellationToken cancellationToken)
        => _notifications.ListFailureGroupsAsync(query.FromUtc, query.ToUtc, cancellationToken);
}
