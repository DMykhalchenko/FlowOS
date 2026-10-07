// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications;

// #7149 — a quiet-hours window is STORED as wall-clock times in an IANA zone, and the dispatcher keeps reading it
// there. The settings body SHOWS it in the viewer's own zone, so the two have to be converted at the edge in both
// directions; the same wall-clock time is a different instant in a different zone, and only the instant is shared.
public static class QuietHoursClock
{
    // The offset of a zone depends on the date (DST), so a wall-clock time has no fixed conversion — it is
    // converted on `reference`'s date in `fromZoneId`. An unknown zone leaves the time untouched rather than
    // guessing: showing the stored time is wrong by an offset, throwing is wrong by a whole page.
    public static TimeOnly Convert(TimeOnly time, string fromZoneId, string toZoneId, DateTimeOffset reference)
    {
        if (string.Equals(fromZoneId, toZoneId, StringComparison.Ordinal)
            || !TimeZoneInfo.TryFindSystemTimeZoneById(fromZoneId, out var from)
            || !TimeZoneInfo.TryFindSystemTimeZoneById(toZoneId, out var to))
            return time;

        var localDate = TimeZoneInfo.ConvertTime(reference, from).Date;
        var wall = DateTime.SpecifyKind(localDate + time.ToTimeSpan(), DateTimeKind.Unspecified);
        if (from.IsInvalidTime(wall)) wall = wall.AddHours(1);

        var instant = new DateTimeOffset(wall, from.GetUtcOffset(wall));
        return TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, to).DateTime);
    }
}
