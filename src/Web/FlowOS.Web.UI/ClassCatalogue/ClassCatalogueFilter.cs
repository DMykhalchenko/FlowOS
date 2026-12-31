// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>The times of day a visitor may ask for, any number at once (D52-C16): before noon, 12–17, from 17, by the studio's clock.</summary>
[Flags]
public enum ClassCatalogueTimes
{
    None = 0,
    Morning = 1,
    Day = 2,
    Evening = 4,
}

/// <summary>The day a visitor narrows a catalogue page to (visibility baseline §4.4: <c>?day=</c>).</summary>
public enum ClassCatalogueDay
{
    Today,
    Tomorrow,
    Weekend,
}

/// <summary>
/// The filters of a catalogue page — query strings only (<c>?d=</c> one discipline, <c>?day=</c>, <c>?free=1</c>, <c>?trial=1</c>, <c>?teacher=</c>, <c>?from=</c>, <c>?to=</c>, <c>?time=</c>), never a URL of their own, never in the sitemap, and every
/// filtered state carries the canonical of the unfiltered page (§4.4). There is no level filter: a class carries no level, and a filter over nothing is a control that always empties the page.
/// </summary>
public sealed record ClassCatalogueFilter(
    string? Discipline, ClassCatalogueDay? Day, bool FreeSeats, bool Trial, string? Teacher,
    // D52-C16 — a range of dates (both ends included) and times of day: ?from=, ?to=, ?time=morning,evening.
    DateOnly? RangeFrom = null, DateOnly? RangeTo = null, ClassCatalogueTimes Times = ClassCatalogueTimes.None)
{
    private const string DateFormat = "yyyy-MM-dd";

    public static ClassCatalogueFilter None { get; } = new(null, null, false, false, null);

    /// <summary>A date or a time of day is asked for.</summary>
    public bool HasWhen => RangeFrom is not null || Times != ClassCatalogueTimes.None;

    public ClassCatalogueFilter WithoutWhen() => this with { RangeFrom = null, RangeTo = null, Times = ClassCatalogueTimes.None };

    public bool IsActive => this != None;

    /// <summary>Reads the query-string values; an unknown <c>day</c> or a flag that is not <c>1</c> is no filter, never an error.</summary>
    public static ClassCatalogueFilter From(string? discipline, string? day, string? free, string? trial, string? teacher, string? from = null, string? to = null, string? time = null)
    {
        var (first, last) = Range(Date(from), Date(to));
        return new(
        string.IsNullOrWhiteSpace(discipline) ? null : discipline.Trim(),
        day?.Trim().ToLowerInvariant() switch
        {
            "today" => ClassCatalogueDay.Today,
            "tomorrow" => ClassCatalogueDay.Tomorrow,
            "weekend" => ClassCatalogueDay.Weekend,
            _ => null,
        },
        free == "1",
        trial == "1",
        string.IsNullOrWhiteSpace(teacher) ? null : teacher.Trim(),
        first, last, ParseTimes(time));
    }

    public static string DateKey(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    public static string TimesKey(ClassCatalogueTimes times) => string.Join(',', new[] { ClassCatalogueTimes.Morning, ClassCatalogueTimes.Day, ClassCatalogueTimes.Evening }
        .Where(t => times.HasFlag(t)).Select(t => t switch { ClassCatalogueTimes.Morning => "morning", ClassCatalogueTimes.Day => "day", _ => "evening" }));

    public static ClassCatalogueTimes TimeOf(int hour) => hour switch { < 12 => ClassCatalogueTimes.Morning, < 17 => ClassCatalogueTimes.Day, _ => ClassCatalogueTimes.Evening };

    private static DateOnly? Date(string? value) => DateOnly.TryParseExact(value?.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    // One end alone is that one day; ends given the wrong way round are read the right way.
    private static (DateOnly?, DateOnly?) Range(DateOnly? from, DateOnly? to)
    {
        var first = from ?? to;
        var last = to ?? from;
        return first > last ? (last, first) : (first, last);
    }

    private static ClassCatalogueTimes ParseTimes(string? value) =>
        (value ?? string.Empty).ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Aggregate(
            ClassCatalogueTimes.None,
            (all, part) => all | part switch { "morning" => ClassCatalogueTimes.Morning, "day" => ClassCatalogueTimes.Day, "evening" => ClassCatalogueTimes.Evening, _ => ClassCatalogueTimes.None });

    public static string DayKey(ClassCatalogueDay day) => day switch
    {
        ClassCatalogueDay.Today => "today",
        ClassCatalogueDay.Tomorrow => "tomorrow",
        _ => "weekend",
    };

    /// <summary>The rows this filter keeps. <paramref name="localDate"/> reads a row's start in the studio's time zone, <paramref name="today"/> is the studio's today.</summary>
    public IReadOnlyList<ClassCatalogueRow> Apply(IReadOnlyList<ClassCatalogueRow> rows, Func<DateTimeOffset, DateTime> localDate, DateTime today) =>
        !IsActive ? rows : [.. rows.Where(r => Keeps(r, localDate(r.StartUtc), today.Date))];

    private bool Keeps(ClassCatalogueRow row, DateTime start, DateTime today)
    {
        var day = start.Date;
        var date = DateOnly.FromDateTime(start);
        if (date < RangeFrom || date > RangeTo)
            return false;
        if (Times != ClassCatalogueTimes.None && !Times.HasFlag(TimeOf(start.Hour)))
            return false;
        if (Discipline is not null && !string.Equals(row.Discipline, Discipline, StringComparison.OrdinalIgnoreCase))
            return false;
        if (FreeSeats && row.FreeSeats is not > 0)
            return false;
        if (Trial && row.TrialKopecks is null)
            return false;
        if (Teacher is not null && !string.Equals(row.TeacherId?.ToString("N"), Teacher, StringComparison.OrdinalIgnoreCase))
            return false;

        return Day switch
        {
            ClassCatalogueDay.Today => day == today,
            ClassCatalogueDay.Tomorrow => day == today.AddDays(1),
            ClassCatalogueDay.Weekend => day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday,
            _ => true,
        };
    }
}
