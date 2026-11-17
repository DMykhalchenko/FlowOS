// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application;

// DEC-265 (D22-R4) — what the worker of a FALLBACK channel does with a request: send it, hold it, or drop it because the push it stands behind
// was delivered. One matter, one notification per device: the same fact is not repeated in Telegram when the push arrived.
public enum FallbackDecision
{
    // Not a fallback, or the push it stands behind was not delivered (no row, failed, undeliverable): send as any request.
    Send = 0,

    // The push is still in flight; leave this request for the next cycle.
    Wait = 1,

    // The push was delivered; this request is the duplicate.
    Suppress = 2,
}

public static class FallbackDelivery
{
    public const string SuppressedReason = "push_delivered";

    public static async Task<FallbackDecision> DecideAsync(NotificationRequest notification, INotificationFallbackStatusQuery notifications, CancellationToken cancellationToken)
    {
        if (!notification.Parameters.TryGetValue(NotificationParameterKeys.FallbackOf, out var of)
            || !Enum.TryParse<NotificationChannel>(of, out var first))
            return FallbackDecision.Send;

        var status = await notifications
            .GetStatusForCorrelationAsync(notification.TenantIdOrNull, notification.RecipientRef, notification.CorrelationKey, first, cancellationToken)
            .ConfigureAwait(false);

        return status switch
        {
            NotificationDeliveryStatus.Sent => FallbackDecision.Suppress,
            NotificationDeliveryStatus.Requested => FallbackDecision.Wait,
            _ => FallbackDecision.Send,
        };
    }
}
