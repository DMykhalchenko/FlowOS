// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;

namespace FlowOS.Web.Settings;

// «Маршрут → розділ» (D52-N15 / D52-K5f): the one table that says which settings tree a page outside `/settings` belongs to.
// A page found here carries «‹ Налаштування» above its head (SettingsBackLink) and leads to its tree, never «back by history».
// A null place is the personal list `/settings`; the categories that live inside `/settings` itself keep their own «‹ …».
public static class SettingsRouteTable
{
    public static readonly IReadOnlyList<(string Route, SettingsPlace? Place)> Rows =
    [
        ("/practitioner/instructors", SettingsPlace.Space),
        ("/admin/practitioners", SettingsPlace.Space),
        ("/admin/settings/billing/plans", SettingsPlace.Space),
        ("/practitioner/profile", SettingsPlace.Teach),
        ("/me/whats-new", null),
    ];

    public static string Parent(SettingsPlace? place) => place is { } p ? SettingsPlaces.Href(p) : FacetRoutes.Settings;

    public static string? ParentFor(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var clean = path.Split('?', '#')[0].TrimEnd('/');
        foreach (var (route, place) in Rows)
        {
            if (clean.Equals(route, StringComparison.OrdinalIgnoreCase) || clean.StartsWith(route + "/", StringComparison.OrdinalIgnoreCase))
            {
                return Parent(place);
            }
        }

        return null;
    }
}
