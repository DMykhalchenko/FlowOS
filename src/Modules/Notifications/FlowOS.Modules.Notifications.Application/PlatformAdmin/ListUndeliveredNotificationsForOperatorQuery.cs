// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.PlatformAdmin;

/// <summary>
/// DEC-305 (D34-D2, #7559) «Не доставлено · 24 год». No read-audit entry: the page shows each recipient masked, and a list of
/// masked rows is a queue list in ADR-0022 §2's sense; the opaque reference never leaves the server-side client.
/// </summary>
public sealed record ListUndeliveredNotificationsForOperatorQuery(DateTimeOffset FromUtc, DateTimeOffset ToUtc, int Limit = ListUndeliveredNotificationsForOperatorQuery.DefaultLimit)
{
    public const int DefaultLimit = 200;
}

public sealed class ListUndeliveredNotificationsForOperatorHandler
{
    private readonly IPlatformAdminNotificationRepository _notifications;

    public ListUndeliveredNotificationsForOperatorHandler(IPlatformAdminNotificationRepository notifications)
        => _notifications = notifications;

    public Task<IReadOnlyList<UndeliveredNotification>> HandleAsync(
        ListUndeliveredNotificationsForOperatorQuery query, CancellationToken cancellationToken)
        => _notifications.ListUndeliveredAsync(query.FromUtc, query.ToUtc, query.Limit, cancellationToken);
}
