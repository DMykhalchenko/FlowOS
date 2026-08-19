// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Entities;

namespace FlowOS.Web.Notifications;

// #4133 — the email channel's retry ceiling, and the one rule that reads it, in ONE place.
//
// This is the narrow answer to "should the two email workers share an outcome-recording helper?". They
// should not share the RECORDING: the per-item path writes one row with attempt key `{id}:{n}`, the
// digest path writes N rows with `{id}:digest` and a shared provider id, and a type that claimed to own
// both would own neither. What they must not each hold a copy of is the POLICY — the number, and the
// comparison against it — because that is what silently drifted: the digest path had no ceiling at all
// and recorded a flat `WillRetry: true`, promising a retry no query could deliver.
//
// Per-CHANNEL on purpose, not per-app. Telegram and Messenger cap at 3 against email's 5, and that is a
// real difference in how forgiving each transport is, not an inconsistency to unify away.
internal static class EmailDeliveryRetry
{
    public const int MaxAttempts = 5;

    /// <summary>
    /// Whether a delivery that has just failed TRANSIENTLY will be attempted again. Reads the count as it
    /// stands before the failure is recorded, so callers may ask either side of the mark.
    /// </summary>
    public static bool WillRetryAfterFailure(NotificationRequest notification) =>
        notification.RetryCount + 1 < MaxAttempts;
}
