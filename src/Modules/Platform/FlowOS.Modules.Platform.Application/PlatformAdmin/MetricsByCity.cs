// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// One active space as the metrics by city see it (DEC-316, #7581): its free-text locality, the bookings of the week and whether
/// it grants Pro. It carries no id, no name and no person, so nothing built from it can name a space or a student.
/// </summary>
public readonly record struct SpaceMetricsInput(string? Locality, int BookingsOfTheWeek, bool HasPro);

/// <summary>
/// A row of the table «За містами». <see cref="CitySlug"/> and <see cref="CityNameUk"/> are null on the one row «Інші міста».
/// </summary>
public sealed record CityMetricsRow(string? CitySlug, string? CityNameUk, int Spaces, int Bookings, int ProSpaces)
{
    public bool IsOtherCities => CitySlug is null;
}

/// <summary>
/// D37-M1 / DEC-316 item 1: a city with fewer than <see cref="MinSpacesPerCity"/> spaces goes into «Інші міста», so that the
/// numbers of one space cannot be recognised. A locality the catalogue cannot resolve names no city and goes there too.
/// «Інші міста» itself is shown only when it holds at least that many spaces; below it the row is left out (the total of active
/// spaces is a tile of its own), so no row is ever the figures of fewer than three spaces.
/// </summary>
public static class MetricsByCity
{
    public const int MinSpacesPerCity = 3;

    public static IReadOnlyList<CityMetricsRow> Fold(IEnumerable<SpaceMetricsInput> spaces, ICityReference cities)
    {
        var named = new Dictionary<string, (City City, List<SpaceMetricsInput> Spaces)>(StringComparer.Ordinal);
        var other = new List<SpaceMetricsInput>();

        foreach (var space in spaces)
        {
            if (cities.TryResolveLocality(space.Locality, out var city))
            {
                if (!named.TryGetValue(city.Slug, out var group))
                    named[city.Slug] = group = (city, []);
                group.Spaces.Add(space);
            }
            else
            {
                other.Add(space);
            }
        }

        var rows = new List<CityMetricsRow>();
        foreach (var (_, (city, group)) in named)
        {
            if (group.Count >= MinSpacesPerCity)
                rows.Add(Row(city.Slug, city.NameUk, group));
            else
                other.AddRange(group);
        }

        var ordered = rows
            .OrderByDescending(r => r.Spaces)
            .ThenBy(r => r.CityNameUk, StringComparer.Ordinal)
            .ToList();

        // «Інші міста» is held to the same floor: a row of one or two spaces would be those spaces' own numbers under another name.
        if (other.Count >= MinSpacesPerCity)
            ordered.Add(Row(null, null, other));

        return ordered;
    }

    private static CityMetricsRow Row(string? slug, string? nameUk, List<SpaceMetricsInput> group) =>
        new(slug, nameUk, group.Count, group.Sum(s => s.BookingsOfTheWeek), group.Count(s => s.HasPro));
}
