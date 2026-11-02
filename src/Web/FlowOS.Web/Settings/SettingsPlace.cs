// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;

namespace FlowOS.Web.Settings;

// A place of «Меню» whose settings the page can be narrowed to (`/settings?place=space|teach|learn`, D52-N9 / D52-N12).
public enum SettingsPlace
{
    Space,
    Teach,
    Learn,
}

public static class SettingsPlaces
{
    public static SettingsPlace? Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "space" => SettingsPlace.Space,
        "teach" => SettingsPlace.Teach,
        "learn" => SettingsPlace.Learn,
        _ => null,
    };

    public static string Slug(SettingsPlace place) => place switch
    {
        SettingsPlace.Space => "space",
        SettingsPlace.Teach => "teach",
        _ => "learn",
    };

    // `/settings?place=…` — what the menu's «Налаштування» of that place opens.
    public static string Href(SettingsPlace place) => $"{FacetRoutes.Settings}?place={Slug(place)}";

    // A place the person does not hold is no place: the page falls back to its ordinary list.
    public static bool IsVisible(SettingsPlace place, SettingsTreeContext context) => place switch
    {
        SettingsPlace.Space => context.ShowsSpace,
        SettingsPlace.Teach => context.ShowsTeacher,
        _ => true,
    };
}
