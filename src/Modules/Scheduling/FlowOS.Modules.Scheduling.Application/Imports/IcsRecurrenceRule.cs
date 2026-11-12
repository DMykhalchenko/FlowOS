// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Modules.Scheduling.Application.Imports;

// Google v2 G1 (#10255) — the part of RFC 5545 RRULE a class series uses: FREQ=DAILY or WEEKLY, INTERVAL, BYDAY (weekdays only),
// COUNT, UNTIL. A rule outside that (MONTHLY, YEARLY, BYSETPOS, an ordinal weekday like 2MO) does not parse — Parse returns null and the
// handler reports the series as one failed row, so nothing is expanded wrongly and nothing disappears.
public sealed record IcsRecurrenceRule(
    bool IsWeekly,
    int Interval,
    IReadOnlyList<DayOfWeek> Days,
    int? Count,
    DateTime? UntilLocal,
    bool UntilIsUtc)
{
    public static IcsRecurrenceRule? Parse(string rule)
    {
        var parts = rule.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Split('=', 2))
            .Where(p => p.Length == 2)
            .ToDictionary(p => p[0].ToUpperInvariant(), p => p[1], StringComparer.Ordinal);

        if (!parts.TryGetValue("FREQ", out var freq) || freq is not ("DAILY" or "WEEKLY"))
            return null;

        // Any other restricting part makes a plain expansion wrong, so it is refused rather than ignored.
        if (parts.Keys.Any(k => k is not ("FREQ" or "INTERVAL" or "BYDAY" or "COUNT" or "UNTIL" or "WKST")))
            return null;

        var interval = 1;
        if (parts.TryGetValue("INTERVAL", out var i) && (!int.TryParse(i, CultureInfo.InvariantCulture, out interval) || interval < 1))
            return null;

        int? count = null;
        if (parts.TryGetValue("COUNT", out var c))
        {
            if (!int.TryParse(c, CultureInfo.InvariantCulture, out var n) || n < 1)
                return null;

            count = n;
        }

        var days = new List<DayOfWeek>();
        if (parts.TryGetValue("BYDAY", out var byDay))
        {
            if (freq == "DAILY")
                return null;

            foreach (var token in byDay.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (ToDay(token) is not { } day)
                    return null;

                days.Add(day);
            }
        }

        DateTime? until = null;
        var untilUtc = false;
        if (parts.TryGetValue("UNTIL", out var u))
        {
            if (IcsCalendarReader.ParseTime(new Dictionary<string, string>(), u) is not { } t)
                return null;

            until = t.IsDateOnly ? t.Local.Date.AddDays(1).AddTicks(-1) : t.Local;
            untilUtc = t.IsUtc;
        }

        return new IcsRecurrenceRule(freq == "WEEKLY", interval, days, count, until, untilUtc);
    }

    private static DayOfWeek? ToDay(string token) => token.ToUpperInvariant() switch
    {
        "MO" => DayOfWeek.Monday,
        "TU" => DayOfWeek.Tuesday,
        "WE" => DayOfWeek.Wednesday,
        "TH" => DayOfWeek.Thursday,
        "FR" => DayOfWeek.Friday,
        "SA" => DayOfWeek.Saturday,
        "SU" => DayOfWeek.Sunday,
        _ => null,
    };

    // The occurrences' start wall-clock times, in the event's own zone, from DTSTART up to and including `horizonLocal`, never more than
    // `maxCount`. COUNT is counted from DTSTART, so occurrences before the caller's window still use it up.
    public IEnumerable<DateTime> Expand(DateTime startLocal, DateTime horizonLocal, Func<DateTime, DateTime?> untilToLocal)
    {
        var until = UntilLocal is { } u ? untilToLocal(u) ?? u : (DateTime?)null;
        var emitted = 0;

        bool Done(DateTime candidate) =>
            candidate > horizonLocal || (until is { } limit && candidate > limit) || (Count is { } c && emitted >= c);

        if (!IsWeekly)
        {
            for (var day = startLocal; !Done(day); day = day.AddDays(Interval))
            {
                emitted++;
                yield return day;
            }

            yield break;
        }

        var days = Days.Count > 0 ? Days.ToList() : [startLocal.DayOfWeek];
        // Weeks start on Monday (RFC default WKST=MO); INTERVAL counts weeks from the week holding DTSTART.
        var weekStart = startLocal.Date.AddDays(-(((int)startLocal.DayOfWeek + 6) % 7));
        for (var week = weekStart; ; week = week.AddDays(7 * Interval))
        {
            if (week > horizonLocal)
                yield break;

            foreach (var day in days.OrderBy(d => ((int)d + 6) % 7))
            {
                var candidate = week.AddDays(((int)day + 6) % 7).Add(startLocal.TimeOfDay);
                if (candidate < startLocal)
                    continue;

                if (Done(candidate))
                    yield break;

                emitted++;
                yield return candidate;
            }
        }
    }
}
