// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// The delivery-policy class of a notification type (blueprint §Taxonomy, #2859).
//
// Category is the axis that decides whether a person may turn a notification OFF — it is what the
// preference matrix (#2860), quiet hours (#2861) and digest batching (#2862) read. Priority
// (NotificationPriority) is the orthogonal urgency axis. Backed from 1 so a defaulted 0 is never a valid
// category, matching NotificationChannel.
public enum NotificationCategory
{
    // A receipt or state-change the person acted to cause (booking confirmed, waitlist promotion). Always
    // delivered — never fully opt-out-able, because suppressing it would hide the consequence of the
    // person's own action.
    Transactional = 1,

    // Ongoing operational signals the person did not directly trigger (reminders, digests, nudges). On by
    // default, but opt-out-able.
    Operational = 2,

    // Promotional / non-essential. Opt-IN only — off until the person explicitly enables it.
    Marketing = 3
}
