// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Entities;

public enum NotificationDeliveryStatus
{
    Requested = 1,
    Sent = 2,
    Failed = 3,
    // #6412 — a recipient with no address on this channel (a phone-only client, an unlinked Telegram
    // account) is an expected outcome, not a delivery failure: nothing WILL ever retry it, and nothing
    // COULD. Kept distinct from Failed so *Failed alerting (analytics.event_rollup) stops firing on it.
    Undeliverable = 4
}
