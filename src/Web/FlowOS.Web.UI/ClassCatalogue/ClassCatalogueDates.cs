// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>Which calendar of a group page is shown (D52-C16): <c>?view=week</c> or <c>?view=month</c>.</summary>
public enum ClassCatalogueView
{
    Week,
    Month,
}

/// <summary>The dates of the calendar and of the «Коли» sheet: weeks start on Monday, and nothing is offered outside today and the <see cref="ClassCatalogueThresholds.CalendarDays"/> from it.</summary>
public static class ClassCatalogueDates
{
    public static ClassCatalogueView? ViewOf(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "week" => ClassCatalogueView.Week,
        "month" => ClassCatalogueView.Month,
        _ => null,
    };

    public static string ViewKey(ClassCatalogueView view) => view == ClassCatalogueView.Week ? "week" : "month";

    public static DateOnly Last(DateOnly today) => today.AddDays(ClassCatalogueThresholds.CalendarDays - 1);

    public static DateOnly Monday(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public static DateOnly MonthStart(DateOnly date) => new(date.Year, date.Month, 1);

    /// <summary>The days of the whole weeks from <paramref name="first"/> to <paramref name="last"/>.</summary>
    public static IReadOnlyList<DateOnly> Weeks(DateOnly first, DateOnly last)
    {
        var start = Monday(first);
        var end = Monday(last).AddDays(6);
        return [.. Enumerable.Range(0, end.DayNumber - start.DayNumber + 1).Select(start.AddDays)];
    }

    public static IReadOnlyList<DateOnly> Month(DateOnly month) => Weeks(MonthStart(month), MonthStart(month).AddMonths(1).AddDays(-1));

    /// <summary>The day presets of the «Коли» sheet, in the order of the board: today, tomorrow, the weekend ahead, this week, the next one.</summary>
    public static IReadOnlyList<(string Key, DateOnly From, DateOnly To)> Presets(DateOnly today)
    {
        var sunday = Monday(today).AddDays(6);
        var saturday = sunday.AddDays(-1) < today ? today : sunday.AddDays(-1);
        return
        [
            ("Today", today, today),
            ("Tomorrow", today.AddDays(1), today.AddDays(1)),
            ("Weekend", saturday, sunday),
            ("ThisWeek", today, sunday),
            ("NextWeek", sunday.AddDays(1), sunday.AddDays(7)),
        ];
    }

    /// <summary>«10 лист», «10–15 лист», «28 лист – 3 груд»; a longer month form on a wide heading.</summary>
    public static string Label(DateOnly from, DateOnly to, CultureInfo culture, string month = "MMM")
    {
        string Full(DateOnly d) => d.ToString("d " + month, culture).TrimEnd('.');
        if (from == to)
            return Full(from);

        return from.Month == to.Month && from.Year == to.Year
            ? from.Day.ToString(culture) + "–" + Full(to)
            : Full(from) + " – " + Full(to);
    }
}
