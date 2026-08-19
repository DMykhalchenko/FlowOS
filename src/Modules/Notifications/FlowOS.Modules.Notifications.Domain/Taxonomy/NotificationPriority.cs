// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// How urgent a notification is, orthogonal to its NotificationCategory. Quiet hours (#2861) defers
// Normal/Low but never Critical; digest batching (#2862) is eligible for Low only. Backed from 1 so a
// defaulted 0 is never a valid priority.
public enum NotificationPriority
{
    // Must reach the person promptly and bypass a quiet-hours window (e.g. a class cancelled under it).
    Critical = 1,

    // The default: important, but may be deferred by a quiet-hours window.
    Normal = 2,

    // Low-urgency; eligible for digest batching.
    Low = 3
}
