// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>
/// Which catalogue page a URL asks for (visibility baseline §4.1): <c>/classes</c> (no city, no group), <c>/classes/{city}</c>, <c>/classes/{city}/{group}</c>
/// <c>/classes/{city}/{group}/{district}</c> (#10317) and <c>/classes/online/{group}</c>. A segment that names nothing in the city list, the page groups or the
/// city's districts is not a target — the route is an unknown route, not a page with an empty list — and neither is <c>/classes/online</c> alone: online is a
/// reserved slug with a page only per group, and it has no districts.
/// </summary>
public sealed record ClassCatalogueTarget(string? City, string? Group, string? District = null)
{
    public const string Root = "/classes";

    /// <summary>The page's own path, lower case, no trailing slash, no query — its canonical (§4.4). Filters are query strings and never change it.</summary>
    [JsonIgnore]
    public string Path => (City, Group, District) switch
    {
        (null, _, _) => Root,
        (_, null, _) => $"{Root}/{City}",
        (_, _, null) => $"{Root}/{City}/{Group}",
        _ => $"{Root}/{City}/{Group}/{District}",
    };

    /// <summary>The page of the same group in the whole city — the page a district page belongs to; the target itself when it names no district.</summary>
    [JsonIgnore]
    public ClassCatalogueTarget WithoutDistrict => this with { District = null };

    public static ClassCatalogueTarget? TryParse(string? city, string? group, ICityReference cities, ICatalogueReader catalogue) =>
        TryParse(city, group, null, cities, catalogue);

    public static ClassCatalogueTarget? TryParse(string? city, string? group, string? district, ICityReference cities, ICatalogueReader catalogue)
    {
        if (!string.IsNullOrWhiteSpace(district))
        {
            var whole = TryParse(city, group, null, cities, catalogue);
            var districtSlug = district.Trim().ToLowerInvariant();
            return whole is { City: { } c, Group: not null } && c != ICityReference.OnlineSlug
                && cities.TryGetBySlug(c, out var inCity) && inCity.TryGetDistrict(districtSlug, out _)
                ? whole with { District = districtSlug }
                : null;
        }

        if (string.IsNullOrWhiteSpace(city))
            return string.IsNullOrWhiteSpace(group) ? new ClassCatalogueTarget(null, null) : null;

        var citySlug = city.Trim().ToLowerInvariant();
        var isOnline = citySlug == ICityReference.OnlineSlug;
        if (!isOnline && !cities.TryGetBySlug(citySlug, out _))
            return null;

        if (string.IsNullOrWhiteSpace(group))
            return isOnline ? null : new ClassCatalogueTarget(citySlug, null);

        var groupKey = group.Trim().ToLowerInvariant();
        // #13166 (D51-L11) — a direction's key is a target too; whether its page exists is the resolver's decision.
        return ClassCatalogueGroups.All(catalogue).Any(g => string.Equals(g.Key, groupKey, StringComparison.Ordinal))
            || (!isOnline && ClassCatalogueGroups.Direction(catalogue, groupKey) is not null)
            ? new ClassCatalogueTarget(citySlug, groupKey)
            : null;
    }
}
