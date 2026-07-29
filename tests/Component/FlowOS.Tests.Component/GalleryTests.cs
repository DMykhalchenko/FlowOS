using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

// #3303 — the drum opens landed on its FOCUS tile (owner ruling: not the first), marked in markup with
// data-gallery-focus so js/app.js can centre it — the horizontal twin of the feed drum's data-fd-now.
// These guard the MARKER the runtime centring depends on; the live centring itself is the
// `gallery-drum-opens-on-focus` claim (claims.js). Without a marked cell app.js has nothing to land on,
// so a regression that dropped the attribute would silently restore the flush-left bug — invisible to a
// test that only counts .gallery-cell.
public sealed class GalleryTests : FlowOSTestContext
{
    private static string[] Refs(int n) => Enumerable.Range(0, n).Select(i => $"/media/p.abc.def{i}").ToArray();

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    [InlineData(5, 2)]
    public void FocusMarker_IsOnTheMiddleTile_NeverTheFirstForThreeOrMore(int count, int expectedIndex)
    {
        var cut = Render<Gallery>(p => p
            .Add(g => g.Items, Refs(count))
            .Add(g => g.Label, "Gallery"));

        var cells = cut.FindAll(".gallery-cell");
        Assert.Equal(count, cells.Count);

        var marked = cells
            .Select((c, i) => (c, i))
            .Where(x => x.c.HasAttribute("data-gallery-focus"))
            .ToList();

        Assert.Single(marked);
        Assert.Equal(expectedIndex, marked[0].i);
    }

    // #3355 — the drum hides its scroll chrome, and since the scrollbar rule was hoisted into ONE global
    // rule in app.css that hiding is no longer the component's own CSS: it is the named .scroll-chrome-none
    // opt-out, which must be ON THE ROOT to take effect. Lose the class and the drum silently grows a
    // scrollbar across its edge mask — a change no bUnit assertion about cells would notice, and one the
    // live claim (scrollbar-canon-is-one-global-rule) cannot see either, since that claim tests the opt-out
    // class itself, not who wears it. This guards the link between them.
    [Fact]
    public void Root_CarriesTheScrollChromeOptOut()
    {
        var cut = Render<Gallery>(p => p
            .Add(g => g.Items, Refs(3))
            .Add(g => g.Label, "Gallery"));

        var root = cut.Find(".gallery");
        Assert.Contains("scroll-chrome-none", root.GetAttribute("class"));
    }

    // #3310 — the practitioner's designated photo, not the middle tile, is what the drum opens on. Same
    // marker, same centring code; only which cell carries it changes.
    [Fact]
    public void FocusMarker_IsOnTheDesignatedTile_NotTheMiddle()
    {
        var cut = Render<Gallery>(p => p
            .Add(g => g.Items, Refs(5))
            .Add(g => g.FocusRef, "p.abc.def4")
            .Add(g => g.Label, "Gallery"));

        var marked = cut.FindAll(".gallery-cell")
            .Select((c, i) => (c, i))
            .Where(x => x.c.HasAttribute("data-gallery-focus"))
            .ToList();

        Assert.Single(marked);
        Assert.Equal(4, marked[0].i);
    }

    // A designation whose photo is gone (deleted from another surface, or a stale render) must not leave the
    // drum with NO marker — app.js would then have nothing to land on and the drum would open flush-left,
    // which is exactly the #3303 defect this marker exists to prevent.
    [Fact]
    public void FocusRefNoLongerInItems_FallsBackToTheMiddleTile()
    {
        var cut = Render<Gallery>(p => p
            .Add(g => g.Items, Refs(5))
            .Add(g => g.FocusRef, "p.abc.deleted")
            .Add(g => g.Label, "Gallery"));

        var marked = cut.FindAll(".gallery-cell")
            .Select((c, i) => (c, i))
            .Where(x => x.c.HasAttribute("data-gallery-focus"))
            .ToList();

        Assert.Single(marked);
        Assert.Equal(2, marked[0].i);
    }

    [Fact]
    public void EmptyGallery_RendersNoCellsAndNoFocusMarker()
    {
        var cut = Render<Gallery>(p => p
            .Add(g => g.Items, System.Array.Empty<string>())
            .Add(g => g.Label, "Gallery"));

        Assert.Empty(cut.FindAll(".gallery-cell"));
        Assert.Empty(cut.FindAll("[data-gallery-focus]"));
    }
}
