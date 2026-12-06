// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Queries;

/// <summary>
/// A series stores no cadence — its classes share one id and nothing else — so «щотижня» (board SeekMatchEmail, #12147) is read from the dates themselves: at least two, and
/// every gap a whole number of weeks, the shortest exactly one. A skipped or cancelled week keeps it weekly; a monthly series, or two dates a few days apart, does not.
/// </summary>
public static class SeriesCadence
{
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);

    // A clock change moves the same local hour by an hour in UTC.
    private static readonly TimeSpan DaylightSlack = TimeSpan.FromHours(1);

    public static bool IsWeekly(IEnumerable<DateTimeOffset> starts)
    {
        var ordered = starts.Distinct().Order().ToList();
        if (ordered.Count < 2)
            return false;

        var gaps = ordered.Zip(ordered.Skip(1), (earlier, later) => later - earlier).ToList();
        return gaps.All(IsWholeWeeks) && gaps.Any(g => Math.Abs((g - Week).TotalMinutes) <= DaylightSlack.TotalMinutes);
    }

    private static bool IsWholeWeeks(TimeSpan gap)
    {
        var weeks = Math.Round(gap / Week);
        return weeks >= 1 && Math.Abs((gap - weeks * Week).TotalMinutes) <= DaylightSlack.TotalMinutes;
    }
}
