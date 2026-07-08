using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// FlowRing — the shared ring/drum geometry behind FlowFeedGroupBar (§6a) and SettingsCategoryDrum (§4a).
public sealed class FlowRingTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<FlowRingItem> Three =
    [
        new("a", "Альфа", Count: 3),
        new("b", "Бета"),
        new("c", "Гамма", Filled: true),
    ];

    [Fact]
    public void CentresActive_AndPeeksBothNeighbours_WithWrap()
    {
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, Three)
            .Add(p => p.ActiveId, "a"));

        Assert.Contains("fr-active", cut.Markup);
        Assert.Contains("Альфа", cut.Markup);   // active centred
        Assert.Contains("fr-prev", cut.Markup);
        Assert.Contains("fr-next", cut.Markup);
        Assert.Contains("Гамма", cut.Markup);    // prev peek wraps to the last item
        Assert.Contains("Бета", cut.Markup);     // next peek
    }

    [Fact]
    public void TwoItems_ShowOnlyOnePeek_NotTheSameNeighbourTwice()
    {
        // #2026 — with exactly 2 items, prev and next both wrap to the same single other item;
        // rendering it as a peek on both sides read as three tabs where two were identical
        // ("Discover | Latest | Discover"). Only the next-side peek should render.
        IReadOnlyList<FlowRingItem> two =
        [
            new("discover", "Discover"),
            new("latest", "Latest"),
        ];

        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, two)
            .Add(p => p.ActiveId, "latest"));

        Assert.Empty(cut.FindAll(".fr-prev"));
        Assert.Single(cut.FindAll(".fr-peek"));
        Assert.Single(cut.FindAll(".fr-next"));
        Assert.Contains("Discover", cut.Markup);
    }

    [Fact]
    public void SingleItem_HasNoPeeksOrStripes()
    {
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, new[] { new FlowRingItem("only", "Єдина") })
            .Add(p => p.ActiveId, "only"));

        Assert.Contains("fr-active", cut.Markup);
        Assert.DoesNotContain("fr-peek", cut.Markup);
        Assert.DoesNotContain("fr-stripe", cut.Markup);
    }

    [Fact]
    public void CountBadge_RendersOnActive_WhenPositive()
    {
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, Three)
            .Add(p => p.ActiveId, "a"));

        Assert.Contains("fr-count", cut.Markup);
    }

    [Fact]
    public void CheckMarker_RendersOnActive_WhenFilled()
    {
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, Three)
            .Add(p => p.ActiveId, "c"));

        Assert.Contains("fr-check", cut.Markup);
    }

    [Fact]
    public void LockedNeighbour_ShowsLockGlyph_AndIsInert()
    {
        IReadOnlyList<FlowRingItem> items =
        [
            new("open", "Відкрита"),
            new("gated", "Замкнена", Locked: true),
        ];

        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, items)
            .Add(p => p.ActiveId, "open"));

        // The locked sibling peeks as an inert div, not a button, and carries the lock affordance.
        Assert.Contains("fr-peek--lk", cut.Markup);
        Assert.Contains("aria-disabled=\"true\"", cut.Markup);
        Assert.Contains("fr-lkic", cut.Markup);
        Assert.Empty(cut.FindAll("button.fr-next"));
    }

    // #2263 — the settings variant still tags its root class (a CSS/test hook), but no longer carries a
    // different cell width; feed and settings rings render the same size.
    [Fact]
    public void SettingsVariant_TagsRoot()
    {
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, Three)
            .Add(p => p.ActiveId, "a")
            .Add(p => p.Variant, FlowRingVariant.Settings));

        Assert.Contains("fr--settings", cut.Markup);
    }
}
