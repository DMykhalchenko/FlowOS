// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Modules.Notifications.Application.Queries;

// The read shape of a person's quiet-hours setting (#2861). A person who never set one reads back the
// disabled default so the UI has values to show.
public sealed record QuietHoursDto(bool IsEnabled, TimeOnly Start, TimeOnly End, string TimeZoneId,
    QuietHoursPassThrough PassThrough = QuietHoursPassThrough.None)
{
    public static QuietHoursDto From(PlatformQuietHours quietHours) =>
        new(quietHours.IsEnabled, quietHours.Start, quietHours.End, quietHours.TimeZoneId, quietHours.PassThrough);

    // The default shown to a person who has not configured quiet hours: off, with a sensible night window.
    public static QuietHoursDto Disabled(string timeZoneId) =>
        new(false, new TimeOnly(22, 0), new TimeOnly(7, 0), timeZoneId);
}
