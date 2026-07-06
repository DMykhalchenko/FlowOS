using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// FlowRing — the shared FLAT wrap-ring behind FlowFeedGroupBar (§6a) and SettingsCategoryDrum (§4a).
// Active centred (fr-d0); the whole track slides (translateX) so the ring rotates; peeks recede via
// scale+opacity (fr-d1/fr-d2), NEVER rotateY (§6a: rotation must never distort the text).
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

        Assert.NotEmpty(cut.FindAll(".fr-d0"));      // an active cell is rendered
        Assert.Contains("Альфа", cut.Markup);         // active centred
        Assert.NotEmpty(cut.FindAll(".fr-d1"));      // ±1 peek neighbours present
        Assert.Contains("Гамма", cut.Markup);         // prev-side neighbour wraps to the last item
        Assert.Contains("Бета", cut.Markup);          // next-side neighbour
        Assert.Contains("translateX", cut.Markup);    // the track slides — the ring rotates
    }

    [Fact]
    public void FlatRing_NoRotateY_TrackSlidesInstead()
    {
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, Three)
            .Add(p => p.ActiveId, "a"));

        // §6a — the ring rotation is a flat track translate, never a rotateY/perspective barrel that
        // would foreshorten the label text.
        Assert.DoesNotContain("rotateY", cut.Markup);
        Assert.DoesNotContain("perspective", cut.Markup);
        Assert.Single(cut.FindAll(".fr-track"));
    }

    [Fact]
    public void TwoItems_ShowOnlyOnePeek_NotTheSameNeighbourTwice()
    {
        // #2026 — with exactly 2 items, the other wraps to both sides ("Discover | Latest | Discover").
        // Only the active + one next-side peek should render.
        IReadOnlyList<FlowRingItem> two =
        [
            new("discover", "Discover"),
            new("latest", "Latest"),
        ];

        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, two)
            .Add(p => p.ActiveId, "latest"));

        Assert.Equal(2, cut.FindAll(".fr-cell").Count);   // active + one peek, not three
        Assert.Contains("Discover", cut.Markup);          // the other item shows once
    }

    [Fact]
    public void SingleItem_HasNoPeeksOrStripes()
    {
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, new[] { new FlowRingItem("only", "Єдина") })
            .Add(p => p.ActiveId, "only"));

        Assert.Single(cut.FindAll(".fr-cell"));
        Assert.NotEmpty(cut.FindAll(".fr-d0"));
        Assert.Empty(cut.FindAll(".fr-d1"));
        Assert.Empty(cut.FindAll(".fr-stripe"));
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

        // The locked sibling peeks as an inert div (not a button) carrying the lock affordance.
        Assert.Contains("fr-cell--lk", cut.Markup);
        Assert.Contains("aria-disabled=\"true\"", cut.Markup);
        Assert.Contains("fr-lkic", cut.Markup);
        Assert.Empty(cut.FindAll("button.fr-cell--lk"));
    }

    [Fact]
    public void SettingsVariant_TagsRoot_ForWiderCells()
    {
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, Three)
            .Add(p => p.ActiveId, "a")
            .Add(p => p.Variant, FlowRingVariant.Settings));

        Assert.Contains("fr--settings", cut.Markup);
    }
}
