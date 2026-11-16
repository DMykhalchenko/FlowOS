// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// The quiet-hours deferral decision (#2861), pure and testable. Deferral is by PRIORITY, not category:
// Critical always delivers now (bypasses the window); Normal/Low requested inside an active window defer to
// the window's end. Deferral is timing-only — the in-app record is created regardless; this only decides
// WHEN a channel dispatch becomes due.
public static class QuietHoursPolicy
{
    // Returns the UTC instant to hold delivery until, or null to deliver immediately.
    //
    // Category plays no part: a Transactional type is held by the window exactly like an Operational one unless it is
    // Critical (pinned by QuietHoursPolicyTests). passThrough (DEC-267) is the kinds the person lets through; it is
    // matched against the type's kind, never against its category, so it cannot weaken Mandatory.
    public static DateTimeOffset? DeferUntil(
        QuietHoursWindow? window, NotificationPriority priority, DateTimeOffset nowUtc,
        QuietHoursPassThrough passThrough = QuietHoursPassThrough.None, string? templateKey = null)
    {
        if (window is null || priority == NotificationPriority.Critical)
            return null;

        if (templateKey is not null && (QuietHoursPassThroughMap.KindOf(templateKey) & passThrough) != 0)
            return null;

        return window.Value.Contains(nowUtc) ? window.Value.EndsAtUtc(nowUtc) : null;
    }
}
