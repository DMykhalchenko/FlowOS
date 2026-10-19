// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Entities;

namespace FlowOS.Web.Notifications;

// #7454 — the Web-Push channel's retry ceiling, the EmailDeliveryRetry pattern. Per-channel on purpose: a push endpoint that is merely
// unreachable rarely recovers across many cycles, so push caps at 3 like Telegram/Messenger, not email's 5. A 404/410 is not a retry at all
// (the subscription is removed); only a transient failure counts against this.
internal static class WebPushDeliveryRetry
{
    public const int MaxAttempts = 3;

    public static bool WillRetryAfterFailure(NotificationRequest notification) => notification.RetryCount + 1 < MaxAttempts;
}
