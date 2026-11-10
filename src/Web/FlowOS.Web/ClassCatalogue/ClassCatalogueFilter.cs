// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>The day a visitor narrows a catalogue page to (visibility baseline §4.4: <c>?day=</c>).</summary>
public enum ClassCatalogueDay
{
    Today,
    Tomorrow,
    Weekend,
}

/// <summary>
/// The filters of a catalogue page — query strings only (<c>?d=</c> one discipline, <c>?day=</c>, <c>?free=1</c>, <c>?trial=1</c>, <c>?teacher=</c>), never a URL of their own, never in the sitemap, and every
/// filtered state carries the canonical of the unfiltered page (§4.4). There is no level filter: a class carries no level, and a filter over nothing is a control that always empties the page.
/// </summary>
public sealed record ClassCatalogueFilter(string? Discipline, ClassCatalogueDay? Day, bool FreeSeats, bool Trial, string? Teacher)
{
    public static ClassCatalogueFilter None { get; } = new(null, null, false, false, null);

    public bool IsActive => this != None;

    /// <summary>Reads the query-string values; an unknown <c>day</c> or a flag that is not <c>1</c> is no filter, never an error.</summary>
    public static ClassCatalogueFilter From(string? discipline, string? day, string? free, string? trial, string? teacher) => new(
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
        string.IsNullOrWhiteSpace(teacher) ? null : teacher.Trim());

    public static string DayKey(ClassCatalogueDay day) => day switch
    {
        ClassCatalogueDay.Today => "today",
        ClassCatalogueDay.Tomorrow => "tomorrow",
        _ => "weekend",
    };

    /// <summary>The rows this filter keeps. <paramref name="localDate"/> reads a row's start in the studio's time zone, <paramref name="today"/> is the studio's today.</summary>
    public IReadOnlyList<ClassCatalogueRow> Apply(IReadOnlyList<ClassCatalogueRow> rows, Func<DateTimeOffset, DateTime> localDate, DateTime today) =>
        !IsActive ? rows : [.. rows.Where(r => Keeps(r, localDate(r.StartUtc).Date, today.Date))];

    private bool Keeps(ClassCatalogueRow row, DateTime day, DateTime today)
    {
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
