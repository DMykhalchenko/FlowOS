// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// The words around an owner's value on a condition («до 6 год», «до укриття 2 хв», «укриття в будівлі»). One
/// formatter for every surface that draws a condition — the public «Умови» and the class sheet's badges
/// (#7740) — so the two cannot drift into saying a shelter differently.
/// </summary>
internal static class StudioConditionDetailText
{
    public static string? For(StudioPublicConditionItem item, IStringLocalizer<StudioConditionsResource> words)
    {
        if (item.ShelterMinutes is 0)
            return words["Conditions.ShelterInside"].Value;
        if (item.ShelterMinutes is { } minutes)
            return string.Format(words["Conditions.Shelter"].Value, minutes);
        if (item.Hours is { } hours)
            return string.Format(words["Conditions.HoursUpTo"].Value, hours);
        if (item.Floor is { } floor)
            return string.Format(words["Conditions.Floor"].Value, floor);
        if (item.Choice is { } choice)
        {
            var known = words["Conditions.Choice." + choice];
            return known.ResourceNotFound ? choice : known.Value;
        }

        return null;
    }

    /// <summary>The owner's own words for where the shelter is («підвал») — a second line of the pill, never
    /// part of the formula, so the formula reads the same as the alarm banner's.</summary>
    public static string? Where(StudioPublicConditionItem item) =>
        item.ShelterMinutes is not null && !string.IsNullOrWhiteSpace(item.ShelterWhere) ? item.ShelterWhere.Trim() : null;
}
