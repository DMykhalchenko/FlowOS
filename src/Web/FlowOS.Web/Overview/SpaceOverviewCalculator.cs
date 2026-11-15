// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Overview;

// One closed class of the period: a class of the space that was opened and sealed, with the number of Students marked Present. Start is its start in the owner's zone, where
// «week» and «time of day» are read.
public sealed record ClosedClass(string Title, DateTime LocalStart, int Capacity, int Present);

// The arithmetic of the overview, with no I/O — windows in the owner's zone, the comparison, the fill, the weeks. The client gathers; this decides, so a number is checked against its source in one place (#7462).
public static class SpaceOverviewCalculator
{
    // Five weeks is what the board draws for a week and for a month; a quarter shows all of its own.
    public const int WeeksShownForAWeek = 5;

    public static (OverviewRange Current, OverviewRange Previous) Windows(OverviewPeriod period, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, zone).DateTime);
        var (first, nextFirst, previousFirst) = period switch
        {
            OverviewPeriod.Week => (StartOfWeek(today), StartOfWeek(today).AddDays(7), StartOfWeek(today).AddDays(-7)),
            OverviewPeriod.Month => (new DateOnly(today.Year, today.Month, 1), new DateOnly(today.Year, today.Month, 1).AddMonths(1), new DateOnly(today.Year, today.Month, 1).AddMonths(-1)),
            _ => QuarterBounds(today),
        };

        return (Range(first, nextFirst, zone), Range(previousFirst, first, zone));
    }

    // Monday-first, the week of the board and of the calendar.
    public static DateOnly StartOfWeek(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    // The change against the previous period, in whole percent. There is none when the previous period is empty or unknown: «+∞%» is not a comparison.
    public static int? PercentChange(long current, long? previous)
        => previous is > 0 ? (int)Math.Round((current - previous.Value) * 100d / previous.Value, MidpointRounding.AwayFromZero) : null;

    // The change of a share is in points, not percent of a percent: 72% against 68% is «+4 п.».
    public static int? PointsChange(double current, double? previous)
        => previous is { } before ? (int)Math.Round((current - before) * 100d, MidpointRounding.AwayFromZero) : null;

    // The share of the places of these closed classes that were taken. A class that took more than it holds (a walk-in over the capacity) counts as full, not as more than full, and a class with no capacity
    // set has no places to fill and is left out. No class with places → no ratio: that is «замало даних», not 0%.
    public static double? Fill(IEnumerable<ClosedClass> classes)
    {
        long places = 0, taken = 0;
        foreach (var held in classes.Where(c => c.Capacity > 0))
        {
            places += held.Capacity;
            taken += Math.Min(held.Present, held.Capacity);
        }

        return places == 0 ? null : (double)taken / places;
    }

    public static IReadOnlyList<OverviewClassFill> ClassRows(IEnumerable<ClosedClass> classes)
        => classes
            .Where(c => c.Capacity > 0)
            .GroupBy(c => (Title: c.Title.Trim(), Time: TimeOnly.FromDateTime(c.LocalStart)))
            .Select(g => new OverviewClassFill(
                g.Key.Title,
                g.Select(c => c.LocalStart.DayOfWeek).Distinct().OrderBy(d => ((int)d + 6) % 7).ToList(),
                g.Key.Time,
                g.Count(),
                Fill(g)!.Value))
            .OrderByDescending(r => r.Fill)
            .ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.StartTime)
            .ToList();

    // The weeks the bars stand for: those of the period itself, and for a week the five ending with it. The week that holds today is unfinished.
    public static OverviewRange WeeksRange(OverviewPeriod period, OverviewRange current, TimeZoneInfo zone)
    {
        var first = period == OverviewPeriod.Week ? current.FirstDay.AddDays(-7 * (WeeksShownForAWeek - 1)) : StartOfWeek(current.FirstDay);
        var last = StartOfWeek(current.LastDay).AddDays(6);
        return Range(first, last.AddDays(1), zone);
    }

    public static IReadOnlyList<OverviewWeek> Weeks(OverviewRange weeksRange, IEnumerable<ClosedClass> classes, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, zone).DateTime);
        var perWeek = classes
            .GroupBy(c => StartOfWeek(DateOnly.FromDateTime(c.LocalStart)))
            .ToDictionary(g => g.Key, g => g.Sum(c => c.Present));

        var weeks = new List<OverviewWeek>();
        for (var monday = weeksRange.FirstDay; monday <= weeksRange.LastDay; monday = monday.AddDays(7))
        {
            var sunday = monday.AddDays(6);
            weeks.Add(new OverviewWeek(monday, sunday, perWeek.GetValueOrDefault(monday), IsUnfinished: today >= monday && today <= sunday));
        }

        return weeks;
    }

    private static (DateOnly First, DateOnly NextFirst, DateOnly PreviousFirst) QuarterBounds(DateOnly today)
    {
        var first = new DateOnly(today.Year, ((today.Month - 1) / 3 * 3) + 1, 1);
        return (first, first.AddMonths(3), first.AddMonths(-3));
    }

    private static OverviewRange Range(DateOnly first, DateOnly nextFirst, TimeZoneInfo zone)
        => new(first, nextFirst.AddDays(-1), StartOfDayUtc(first, zone), StartOfDayUtc(nextFirst, zone));

    // Local midnight as an instant. A zone whose clocks skip midnight (a day that opens at 01:00) has no such instant; the first one that day is used.
    public static DateTimeOffset StartOfDayUtc(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        while (zone.IsInvalidTime(local))
            local = local.AddMinutes(30);

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone), TimeSpan.Zero);
    }
}
