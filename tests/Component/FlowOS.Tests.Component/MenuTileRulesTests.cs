// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-N18 (replaces N14's six): a place of «Меню» has exactly four tiles by priority; an unavailable one is skipped for the next.
public sealed class MenuTileRulesTests
{
    private static MenuTileCandidate T(string id, bool available = true) => new(id, id, "/" + id, "add", available);

    [Fact]
    public void AlwaysAtMostFour_InThePriorityOrder()
    {
        var priority = Enumerable.Range(1, 9).Select(i => T("p" + i)).ToList();

        var picked = MenuTileRules.Pick(priority, []);

        Assert.Equal(MenuTileRules.TilesPerPlace, picked.Count);
        Assert.Equal(4, MenuTileRules.TilesPerPlace);
        Assert.Equal(["p1", "p2", "p3", "p4"], picked.Select(p => p.Id));
    }

    [Fact]
    public void AnUnavailableTile_IsSkipped_AndTheNextTakesItsPlace()
    {
        var priority = new[] { T("a"), T("b", available: false), T("c"), T("d"), T("e"), T("f"), T("g") };

        var picked = MenuTileRules.Pick(priority, []);

        Assert.DoesNotContain("b", picked.Select(p => p.Id));
        Assert.Equal(["a", "c", "d", "e"], picked.Select(p => p.Id));
    }

    [Fact]
    public void TheRowsOfAllAbout_FillWhatThePriorityListCannot_WithoutRepeatingAPage()
    {
        var priority = new[] { T("a"), T("b", available: false) };
        var fallback = new[] { new MenuTileCandidate("row:/a", "a again", "/a", "feed"), new MenuTileCandidate("row:/x", "x", "/x", "feed"), new MenuTileCandidate("row:/y", "y", "/y", "feed") };

        var picked = MenuTileRules.Pick(priority, fallback);

        Assert.Equal(["/a", "/x", "/y"], picked.Select(p => p.Href));
    }

    [Fact]
    public void NoCandidateIsACreateClassTile_ByTheRulesOwnInvariant()
    {
        // The rule has no notion of «create»: the lists the menu builds hold pages, and creation lives in «Створити», «Дії» and «+» (D52-N14).
        Assert.Empty(MenuTileRules.Pick([], []));
    }
}
