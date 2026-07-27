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
