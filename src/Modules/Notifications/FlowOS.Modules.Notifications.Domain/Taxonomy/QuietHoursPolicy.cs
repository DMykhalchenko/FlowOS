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
    public static DateTimeOffset? DeferUntil(QuietHoursWindow? window, NotificationPriority priority, DateTimeOffset nowUtc)
    {
        if (window is null || priority == NotificationPriority.Critical)
            return null;

        return window.Value.Contains(nowUtc) ? window.Value.EndsAtUtc(nowUtc) : null;
    }
}
