// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>
/// Which catalogue page a URL asks for (visibility baseline §4.1): <c>/classes</c> (no city, no group), <c>/classes/{city}</c>, <c>/classes/{city}/{group}</c>
/// and <c>/classes/online/{group}</c>. A segment that names nothing in the city list or the page groups is not a target — the route is an unknown route, not a
/// page with an empty list — and neither is <c>/classes/online</c> alone: online is a reserved slug with a page only per group.
/// </summary>
public sealed record ClassCatalogueTarget(string? City, string? Group)
{
    public const string Root = "/classes";

    /// <summary>The page's own path, lower case, no trailing slash, no query — its canonical (§4.4). Filters are query strings and never change it.</summary>
    public string Path => (City, Group) switch
    {
        (null, _) => Root,
        (_, null) => $"{Root}/{City}",
        _ => $"{Root}/{City}/{Group}",
    };

    public static ClassCatalogueTarget? TryParse(string? city, string? group, ICityReference cities, ICatalogueReader catalogue)
    {
        if (string.IsNullOrWhiteSpace(city))
            return string.IsNullOrWhiteSpace(group) ? new ClassCatalogueTarget(null, null) : null;

        var citySlug = city.Trim().ToLowerInvariant();
        var isOnline = citySlug == ICityReference.OnlineSlug;
        if (!isOnline && !cities.TryGetBySlug(citySlug, out _))
            return null;

        if (string.IsNullOrWhiteSpace(group))
            return isOnline ? null : new ClassCatalogueTarget(citySlug, null);

        var groupKey = group.Trim().ToLowerInvariant();
        return ClassCatalogueGroups.All(catalogue).Any(g => string.Equals(g.Key, groupKey, StringComparison.Ordinal))
            ? new ClassCatalogueTarget(citySlug, groupKey)
            : null;
    }
}
