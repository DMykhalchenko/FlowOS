// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;

namespace FlowOS.Web.Notifications;

// DEC-265 (D22-R4) — the first thing the Telegram / Messenger / Email workers ask of a due request: is it the fallback of a push? A delivered push
// suppresses it (Undeliverable, reason `push_delivered`), a push still in flight holds it for the next cycle, anything else sends it as before.
internal static class FallbackGate
{
    // true when the request was dealt with here and must not be sent this cycle.
    public static async Task<bool> HandledAsync(NotificationRequest notification, IServiceProvider sp, TimeProvider? clock, CancellationToken cancellationToken)
    {
        var decision = await FallbackDelivery
            .DecideAsync(notification, sp.GetRequiredService<INotificationFallbackStatusQuery>(), cancellationToken).ConfigureAwait(false);

        switch (decision)
        {
            case FallbackDecision.Wait:
                return true;
            case FallbackDecision.Suppress:
                var now = (clock ?? TimeProvider.System).GetUtcNow();
                await sp.GetRequiredService<MarkNotificationUndeliverableHandler>().HandleAsync(
                    new MarkNotificationUndeliverableCommand(
                        notification.Id, notification.TenantIdOrNull, $"{notification.Id}:{notification.RetryCount + 1}", FallbackDelivery.SuppressedReason, now),
                    cancellationToken).ConfigureAwait(false);
                return true;
            default:
                return false;
        }
    }
}
