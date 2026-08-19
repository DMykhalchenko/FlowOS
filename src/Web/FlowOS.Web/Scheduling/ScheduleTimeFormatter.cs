// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Scheduling;

// Slot times are stored in UTC; studio admins schedule in local time and must never do timezone
// arithmetic. This converts a UTC instant into the studio's configured timezone for display (#945).
public static class ScheduleTimeFormatter
{
    private const string DisplayFormat = "ddd, dd MMM HH:mm";

    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId) =>
        !string.IsNullOrWhiteSpace(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var tz)
            ? tz
            : TimeZoneInfo.Utc;

    public static string ToStudioLocal(DateTimeOffset utc, TimeZoneInfo timeZone) =>
        TimeZoneInfo.ConvertTime(utc, timeZone).ToString(DisplayFormat, CultureInfo.InvariantCulture);
}
