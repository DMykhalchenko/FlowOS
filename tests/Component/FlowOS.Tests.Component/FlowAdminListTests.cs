using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #2022 — the canon admin list shell: line-rows on tone (no bordered .flow-panel box), and a filled
// empty-state (message + action), never a blank body.
public sealed class FlowAdminListTests : FlowOSTestContext
{
    [Fact]
    public void RendersRows_WhenNotEmpty_OnToneNoPanelBox()
    {
        var cut = Render<FlowAdminList>(p => p
            .Add(c => c.IsEmpty, false)
            .Add(c => c.ChildContent, (RenderFragment)(b => b.AddMarkupContent(0, "<div class=\"row\">a row</div>"))));

        Assert.Contains("a row", cut.Markup);
        Assert.Single(cut.FindAll(".fal-rows"));
        Assert.DoesNotContain("flow-panel", cut.Markup);   // no bordered box (§0)
    }

    [Fact]
    public void RendersFilledEmptyState_WhenEmpty()
    {
        var cut = Render<FlowAdminList>(p => p
            .Add(c => c.IsEmpty, true)
            .Add(c => c.EmptyMessage, "Nothing here yet")
            .Add(c => c.EmptyAction, (RenderFragment)(b => b.AddMarkupContent(0, "<a href=\"/new\">Add</a>"))));

        Assert.Single(cut.FindAll(".fal-empty"));
        Assert.Contains("Nothing here yet", cut.Markup);
        Assert.Contains("Add", cut.Markup);                 // message + action, not blank
        Assert.Empty(cut.FindAll(".fal-rows"));
    }

    // #2451 — a plain text note popped the list in with a layout shift; page-canon §8 requires a
    // skeleton (rows matching the real row shape), not text, for every async region.
    [Fact]
    public void RendersSkeletonRows_WhenLoading_NotAPlainTextNote()
    {
        var cut = Render<FlowAdminList>(p => p
            .Add(c => c.Loading, true)
            .Add(c => c.LoadingText, "Loading…"));

        Assert.Single(cut.FindAll(".fal-skel"));
        Assert.Equal(5, cut.FindAll(".fal-skel-row").Count);
        Assert.NotEmpty(cut.FindAll(".fal-skel-av"));
        Assert.Equal("Loading…", cut.Find(".fal-skel").GetAttribute("aria-label"));
        Assert.Empty(cut.FindAll(".fal-note"));   // the old bare-text branch no longer exists
        Assert.DoesNotContain("flow-panel", cut.Markup);
    }
}
