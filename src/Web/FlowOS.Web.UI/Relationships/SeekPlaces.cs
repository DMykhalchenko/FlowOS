// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.Web.Relationships;

/// <summary>What the request forms show at once and what they keep behind «Інший район ›» (D52-K36; boards SeekFormGeneral, SeekFormDistricts, SeekHallSheet).</summary>
public static class SeekPlaces
{
    private const int DistrictsInView = 4;

    private static readonly string[] CitiesOnBoard = ["kyiv", "lviv", "dnipro"];
    private static readonly string[] DistrictsOnBoard = ["podil", "pechersk", "obolon", "pozniaky"];
    private static readonly StringComparer ByAlphabet = StringComparer.Create(CultureInfo.GetCultureInfo("uk"), ignoreCase: true);

    public static IReadOnlyList<PlaceChoice> AllCities(ICityReference cities) => [.. cities.All.Select(Of)];

    public static IReadOnlyList<PlaceChoice> CitiesInView(ICityReference cities, string? picked) =>
        WithPicked([.. CitiesOnBoard.Select(slug => cities.All.FirstOrDefault(c => c.Slug == slug)).OfType<City>().Select(Of)], AllCities(cities), picked);

    public static IReadOnlyList<PlaceChoice> AllDistricts(City city) => [.. DistrictsByAlphabet(city).Select(Of)];

    /// <summary>A city's districts as a person looks one up: by the Ukrainian alphabet, not in the order of the table (#13966).</summary>
    public static IReadOnlyList<District> DistrictsByAlphabet(City city) => [.. city.Districts.OrderBy(d => d.NameUk, ByAlphabet)];

    /// <summary>The districts the board draws; a city it does not name shows the first ones of its table. A district picked from the list joins them as a chip of its own.</summary>
    public static IReadOnlyList<PlaceChoice> DistrictsInViewOf(City city, string? picked)
    {
        var drawn = DistrictsOnBoard.Select(slug => city.Districts.FirstOrDefault(d => d.Slug == slug)).OfType<District>().ToList();
        return WithPicked([.. (drawn.Count > 0 ? drawn : city.Districts.Take(DistrictsInView)).Select(Of)], AllDistricts(city), picked);
    }

    public static bool HasDistrictsOutOfView(City city) => DistrictsInViewOf(city, picked: null).Count < city.Districts.Count;

    private static IReadOnlyList<PlaceChoice> WithPicked(IReadOnlyList<PlaceChoice> inView, IReadOnlyList<PlaceChoice> all, string? picked) =>
        picked is not null && inView.All(p => p.Slug != picked) && all.FirstOrDefault(p => p.Slug == picked) is { } other ? [.. inView, other] : inView;

    private static PlaceChoice Of(City city) => new(city.Slug, city.NameUk, city.Aliases);

    private static PlaceChoice Of(District district) =>
        new(district.Slug, district.NameUk, district.NameEn is { } en ? [en, .. district.AlternateNames ?? []] : district.AlternateNames ?? []);
}
