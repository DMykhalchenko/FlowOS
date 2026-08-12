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

        // Scoped to the active cell, not the document: the document-wide Contains this assertion used
        // to make passed whichever cell rendered the badge, which is why it never caught #3992.
        Assert.Single(cut.FindAll(".fr-active .fr-count"));
    }

    [Fact]
    public void CheckMarker_RendersOnActive_WhenFilled()
    {
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, Three)
            .Add(p => p.ActiveId, "c"));

        Assert.Single(cut.FindAll(".fr-active .fr-check"));
    }

    // #3992 — the decoration belongs to the cell whose DATA carries it, not to the centred one.
    // Rendering Count/Filled only inside .fr-active meant a peeking group could never show that it
    // had items, contradicting canon §6a ("Label + count only" — stated per cell), the spec's "cell
    // decoration by data present" line, and the mockup, whose dec() runs over every cell.
    [Fact]
    public void CountBadge_RendersOnPeek_NotOnlyOnActive()
    {
        // Active is "b" (no count), so both neighbours peek: "a" carries Count 3, "c" is Filled.
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, Three)
            .Add(p => p.ActiveId, "b"));

        Assert.Empty(cut.FindAll(".fr-active .fr-count"));
        Assert.Single(cut.FindAll(".fr-prev .fr-count"));
        Assert.Equal("3", cut.Find(".fr-prev .fr-count").TextContent.Trim());
    }

    [Fact]
    public void CheckMarker_RendersOnPeek_WhenFilled()
    {
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, Three)
            .Add(p => p.ActiveId, "b"));

        // "c" is the Filled item and peeks on the NEXT side (active "b" is index 1, so next is index 2).
        Assert.Single(cut.FindAll(".fr-next .fr-check"));
    }

    [Fact]
    public void PeekWithoutData_ShowsNoDecoration()
    {
        // The control: a peek with neither Count nor Filled must stay a bare label, or the assertions
        // above would pass for a component that decorates every cell unconditionally.
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, Three)
            .Add(p => p.ActiveId, "a"));

        // Active "a" → next peek is "b", which carries no count and is not filled.
        Assert.Empty(cut.FindAll(".fr-next .fr-count"));
        Assert.Empty(cut.FindAll(".fr-next .fr-check"));
    }

    [Fact]
    public void LockedPeek_KeepsItsOwnDecoration_AlongsideTheLockGlyph()
    {
        IReadOnlyList<FlowRingItem> items =
        [
            new("open", "Відкрита"),
            new("mid", "Середня"),
            new("gated", "Замкнена", Filled: true, Locked: true),
        ];

        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, items)
            .Add(p => p.ActiveId, "open"));

        // The locked branch is a separate render path from the unlocked peek — it carried the lock
        // glyph correctly all along, which is exactly what made the missing Count/Filled look deliberate.
        Assert.Single(cut.FindAll(".fr-peek--lk .fr-check"));
        Assert.Single(cut.FindAll(".fr-peek--lk .fr-lkic"));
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
