// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// D19-S3, #10444 — the line under the name of a space («Аварійне живлення · укриття 150 м»): the rows the host chose for it, in the order
/// they chose, each in the words the «Умови» sheet already uses. A key the page no longer carries is skipped, never drawn as a bare key;
/// null is no line at all.
/// </summary>
internal static class StudioUnderNameLine
{
    private const string Separator = " · ";
    private const string MetroKind = "Metro";

    public static string? Compose(StudioPublicHome home, IStringLocalizer<StudioConditionsResource> words)
    {
        var parts = new List<string>();
        foreach (var key in home.UnderNameKeysOrEmpty)
        {
            var part = key.StartsWith(PlaceCharacteristics.NearbyKeyPrefix, StringComparison.Ordinal)
                ? Nearby(home, key[PlaceCharacteristics.NearbyKeyPrefix.Length..], words)
                : Amenity(home, key, words);
            if (part is not null)
                parts.Add(part);
        }

        return parts.Count == 0 ? null : string.Join(Separator, parts);
    }

    private static string? Nearby(StudioPublicHome home, string kind, IStringLocalizer<StudioConditionsResource> words)
    {
        var row = home.NearbyOrEmpty.FirstOrDefault(n => string.Equals(n.Kind, kind, StringComparison.Ordinal));
        return row is not null && string.Equals(kind, MetroKind, StringComparison.Ordinal)
            ? $"{words["Conditions.Sheet.Metro"].Value} {string.Format(words["Conditions.Sheet.Metres"].Value, row.Metres)}"
            : null;
    }

    private static string? Amenity(StudioPublicHome home, string key, IStringLocalizer<StudioConditionsResource> words)
    {
        var item = home.Conditions?.Groups
            .SelectMany(g => g.Items)
            .FirstOrDefault(i => !i.IsOwn && string.Equals(i.Key, key, StringComparison.Ordinal));
        if (item is null)
            return null;

        var detail = item.ShelterMinutes is > 0 and var minutes
            ? string.Format(words["Conditions.UnderName.Minutes"].Value, minutes)
            : StudioConditionDetailText.For(item, words);
        return detail is null ? item.Name : $"{item.Name} {detail}";
    }
}
