// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.PlatformAdmin;

/// <summary>DEC-321 (D37-I1, #7585) — a channel's row of the operator's table of providers. A date and a count only, so no read-audit entry (ADR-0022 §2).</summary>
public sealed record GetChannelActivityForOperatorQuery(OperatorContext Operator, NotificationChannel Channel, DateTimeOffset FailuresSinceUtc);

public sealed class GetChannelActivityForOperatorHandler
{
    private readonly IPlatformAdminNotificationRepository _notifications;

    public GetChannelActivityForOperatorHandler(IPlatformAdminNotificationRepository notifications) => _notifications = notifications;

    public Task<ProviderActivity> HandleAsync(GetChannelActivityForOperatorQuery query, CancellationToken cancellationToken)
        => _notifications.GetChannelActivityAsync(query.Channel, query.FailuresSinceUtc, cancellationToken);
}
