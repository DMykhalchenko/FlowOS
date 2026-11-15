// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Overview;

// How the numbers of the overview are written (boards Overview, DeskOverview): the change against the previous period, the label of a week, the days of a class row. No I/O, in the reader's culture.
public static class OverviewFormatter
{
    public enum Trend
    {
        None = 0,
        Up = 1,
        Down = 2,
        Same = 3,
    }

    // «↑ 12%» / «↓ 8%» / «без змін»; null when there is nothing to compare with (the previous period is empty or unknown).
    public static (Trend Trend, int Amount)? Change(long current, long? previous)
    {
        if (SpaceOverviewCalculator.PercentChange(current, previous) is not { } percent)
            return null;

        return percent switch { > 0 => (Trend.Up, percent), < 0 => (Trend.Down, -percent), _ => (Trend.Same, 0) };
    }

    public static (Trend Trend, int Amount)? ChangeInPoints(double current, double? previous)
    {
        if (SpaceOverviewCalculator.PointsChange(current, previous) is not { } points)
            return null;

        return points switch { > 0 => (Trend.Up, points), < 0 => (Trend.Down, -points), _ => (Trend.Same, 0) };
    }

    public static string Arrow(Trend trend) => trend switch { Trend.Up => "↑", Trend.Down => "↓", _ => string.Empty };

    // The week of a bar as the board draws it: «1–7», and «29–4» across a month; the month is named only in the accessible label, «1–7 жовт.».
    public static string WeekShort(OverviewWeek week) => $"{week.FirstDay.Day}–{week.LastDay.Day}";

    public static string WeekLong(OverviewWeek week, CultureInfo culture)
    {
        var month = culture.DateTimeFormat.GetAbbreviatedMonthName(week.FirstDay.Month).TrimEnd('.');
        return $"{WeekShort(week)} {month}.";
    }

    // The month of the weeks header («жовтень»): the month of the period's own first day.
    public static string MonthName(DateOnly day, CultureInfo culture) => culture.DateTimeFormat.GetMonthName(day.Month);

    // «до вересня»: the month before, in the genitive that a date uses («12 вересня»), which is what uk-UA gives as MonthGenitiveNames.
    public static string MonthGenitive(DateOnly day, CultureInfo culture) => culture.DateTimeFormat.MonthGenitiveNames[day.Month - 1];

    // «пн, ср · 19:00»: the days a class runs on, short, then its time.
    public static string ClassWhen(OverviewClassFill row, CultureInfo culture)
    {
        var days = string.Join(", ", row.Days.Select(d => culture.DateTimeFormat.GetAbbreviatedDayName(d).TrimEnd('.').ToLower(culture)));
        return $"{days} · {row.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture)}";
    }

    public static string Percent(double share) => ((int)Math.Round(share * 100d, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);
}
