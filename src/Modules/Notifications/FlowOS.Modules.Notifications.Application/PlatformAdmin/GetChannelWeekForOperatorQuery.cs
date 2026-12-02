// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.PlatformAdmin;

/// <summary>DEC-305 (D34-D1, #7559) — the channel cards of the week. Counts only, so no read-audit entry (ADR-0022 §2).</summary>
public sealed record GetChannelWeekForOperatorQuery(IReadOnlyCollection<NotificationChannel> Channels, DateTimeOffset FromUtc, DateTimeOffset ToUtc);

public sealed class GetChannelWeekForOperatorHandler
{
    private readonly IPlatformAdminNotificationRepository _notifications;

    public GetChannelWeekForOperatorHandler(IPlatformAdminNotificationRepository notifications) => _notifications = notifications;

    public Task<IReadOnlyList<ChannelWeek>> HandleAsync(GetChannelWeekForOperatorQuery query, CancellationToken cancellationToken)
        => _notifications.CountChannelWeekAsync(query.Channels, query.FromUtc, query.ToUtc, cancellationToken);
}
