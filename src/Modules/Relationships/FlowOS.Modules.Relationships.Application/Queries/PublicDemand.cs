// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

/// <summary>
/// A card of the public «Попит» (D52-X63, the owner's rulings of 05.12): discipline + format + city. <see cref="Members"/> are numbers that mean
/// nothing outside this one answer — they let a city count each person once without saying who anybody is.
/// </summary>
public sealed record PublicDemandGroup(
    string Discipline, SessionFormat Format, string? City, string? District, SeekDays Days, PartsOfDay Part, bool Beginners, IReadOnlySet<int> Members)
{
    public int People => Members.Count;
}

public static class PublicDemand
{
    private const int ShownDays = 2;

    private static readonly SeekDays[] Week =
        [SeekDays.Monday, SeekDays.Tuesday, SeekDays.Wednesday, SeekDays.Thursday, SeekDays.Friday, SeekDays.Saturday, SeekDays.Sunday];

    private static readonly PartsOfDay[] DayParts = [PartsOfDay.Morning, PartsOfDay.Day, PartsOfDay.Evening];

    public static IReadOnlyList<PublicDemandGroup> Group(IReadOnlyList<OpenSeekRow> rows)
    {
        var numbers = rows.Select(r => r.Student).Distinct().Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);

        // Online is a format, not a place: its groups have no city. A class in person with no city belongs nowhere and is not counted.
        return [.. rows
            .Where(r => r.Format == SessionFormat.Online || r.City is not null)
            .GroupBy(r => (r.Discipline, r.Format, City: r.Format == SessionFormat.Online ? null : r.City))
            .Where(g => People(g) >= AggregateDisclosure.MinimumGroupSize)
            .Select(g => new PublicDemandGroup(
                g.Key.Discipline,
                g.Key.Format,
                g.Key.City,
                g.Key.City is null ? null : DistrictOf(g),
                // Most frequent first; at a tie the earlier day of the week wins.
                Week.Where(d => g.Any(r => r.Days.HasFlag(d)))
                    .OrderByDescending(d => People(g.Where(r => r.Days.HasFlag(d))))
                    .Take(ShownDays)
                    .Aggregate(SeekDays.None, (all, d) => all | d),
                DayParts.OrderByDescending(p => People(g.Where(r => Covers(r, p)))).First(),
                IsForBeginners(g),
                g.Select(r => numbers[r.Student]).ToHashSet()))
            .OrderByDescending(g => g.People)
            .ThenBy(g => g.Discipline, StringComparer.Ordinal)
            .ThenBy(g => g.Format)];
    }

    private static int People(IEnumerable<OpenSeekRow> rows) => rows.Select(r => r.Student).Distinct().Count();

    private static bool Covers(OpenSeekRow row, PartsOfDay part) =>
        ((row.Time is { } time ? PartOfDayBands.Of(time) : row.Parts) & part) != 0;

    // A district is named only when enough of the group named it, so it never points at one or two people.
    private static string? DistrictOf(IEnumerable<OpenSeekRow> rows) => rows
        .Where(r => r.District is not null)
        .GroupBy(r => r.District!)
        .Where(d => People(d) >= AggregateDisclosure.MinimumGroupSize)
        .OrderByDescending(People)
        .ThenBy(d => d.Key, StringComparer.Ordinal)
        .Select(d => d.Key)
        .FirstOrDefault();

    private static bool IsForBeginners(IEnumerable<OpenSeekRow> rows)
    {
        var beginners = People(rows.Where(r => r.Level == SeekLevel.Beginner));
        return beginners >= AggregateDisclosure.MinimumGroupSize && beginners * 2 > People(rows);
    }
}
