// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.PlatformAdmin;

/// <summary>#7553 / D34-O2 — the share of notifications delivered in the window, for the platform home. Counts only: no recipient,
/// tenant or template appears in the answer, so it is not an audited read (ADR-0022 §2).</summary>
public sealed record GetNotificationDeliveryOutcomesForOperatorQuery(DateTimeOffset FromUtc, DateTimeOffset ToUtc);

public sealed class GetNotificationDeliveryOutcomesForOperatorHandler
{
    private readonly IPlatformAdminNotificationRepository _notifications;

    public GetNotificationDeliveryOutcomesForOperatorHandler(IPlatformAdminNotificationRepository notifications) =>
        _notifications = notifications;

    public Task<NotificationDeliveryOutcomes> HandleAsync(
        GetNotificationDeliveryOutcomesForOperatorQuery query, CancellationToken cancellationToken) =>
        _notifications.CountDeliveryOutcomesAsync(query.FromUtc, query.ToUtc, cancellationToken);
}
