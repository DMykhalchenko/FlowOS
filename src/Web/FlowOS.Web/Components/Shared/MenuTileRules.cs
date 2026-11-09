// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// D52-N14 (owner 09.11, boards MenuPlaces*, DeskMenuPlaces*): every place of the left part of «Меню» has EXACTLY six tiles. The list of a place is a priority list; a tile is taken if its page is
// available to the person, and an unavailable one is skipped for the next candidate — the places' own rows («Усе про …») follow the priority list as the fallback. «Створити заняття» is no tile anywhere:
// creation stays in «Створити», «Дії» and «+» of the calendar.
public sealed record MenuTileCandidate(string Id, string Label, string Href, string Icon, bool Available = true, string? Badge = null);

public static class MenuTileRules
{
    public const int TilesPerPlace = 6;

    public static IReadOnlyList<MenuTileCandidate> Pick(IReadOnlyList<MenuTileCandidate> priority, IReadOnlyList<MenuTileCandidate> fallback)
    {
        var picked = new List<MenuTileCandidate>(TilesPerPlace);
        foreach (var candidate in priority.Concat(fallback))
        {
            if (picked.Count == TilesPerPlace)
                break;
            if (candidate.Available && picked.All(p => p.Id != candidate.Id && p.Href != candidate.Href))
                picked.Add(candidate);
        }

        return picked;
    }
}
