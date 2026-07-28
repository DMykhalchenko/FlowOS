using Xunit;

namespace FlowOS.Tests.Component;

// #3299 — the ring (FlowFeedGroupBar) and the count-gated search (FlowFeedToolbar) must sit ABOVE the
// FlowMasterDetail split, as siblings BEFORE it — never inside its <Master> slot. When they lived inside
// the master, opening a detail collapsed the master to its 340px basis and squeezed the ring and search
// with it — an operator saw "the whole feed got crushed". This is the source-structure half of the guard
// (the rendered-DOM half is FeedPageTests.RingAndSearch_RenderOutsideTheMasterDetailSplit).
public sealed class FeedWideOffsetTests
{
    [Fact]
    public void RingAndSearch_AreHoistedAboveTheMasterDetailSplit()
    {
        var razor = ReadRazor();
        int master = razor.IndexOf("<FlowMasterDetail", StringComparison.Ordinal);
        int ring = razor.IndexOf("<FlowFeedGroupBar", StringComparison.Ordinal);
        int search = razor.IndexOf("<FlowFeedToolbar", StringComparison.Ordinal);

        Assert.True(master > 0, "<FlowMasterDetail> not found in FeedPage.razor");
        Assert.True(ring > 0 && ring < master, "the ring must render BEFORE <FlowMasterDetail> (#3299)");
        Assert.True(search > 0 && search < master, "the search must render BEFORE <FlowMasterDetail> (#3299)");

        // ...and neither appears inside the master slot (a child of the master pane is squeezed on open).
        var masterSlot = Between(razor, "<Master>", "</Master>");
        Assert.DoesNotContain("<FlowFeedGroupBar", masterSlot);
        Assert.DoesNotContain("<FlowFeedToolbar", masterSlot);
    }

    // #3332 — hoisting the ring/dots/search above the split (#3299) also made them flex children of a
    // shell that CLAMPS to the viewport while a detail is open (.me-shell:has(.fmd-detail-open)). With the
    // default flex-shrink:1 the ring absorbed that clamp and collapsed 38px → 16px, which dislocated
    // everything calibrated against it: the flattened band read as a stray rail, the dots (sticky top:38)
    // were pushed DOWN into a detached floating row, and the search (sticky top:55) was pushed over the
    // split and clipped the detail card's top — undoing #3300 from outside. Their height must be as
    // invariant as their width, so all three are flex:0 0 auto and only the split absorbs the clamp.
    [Fact]
    public void PinnedHeaderCluster_DoesNotShrinkUnderTheDetailOpenClamp()
    {
        var css = ReadCss();
        int clamp = css.IndexOf(".me-shell:has(.fmd-detail-open)", StringComparison.Ordinal);
        Assert.True(clamp > 0, "the detail-open height clamp is gone — this guard's premise no longer holds (#3332)");

        foreach (var selector in new[] { ".fr", ".fgb-dots", ".ftb" })
        {
            var rule = RuleFor(css, selector);
            Assert.True(
                rule.Contains("flex: 0 0 auto", StringComparison.Ordinal) || rule.Contains("flex-shrink: 0", StringComparison.Ordinal),
                $"the pinned '{selector}' must not shrink under the detail-open clamp — flex: 0 0 auto (#3332)");
        }
    }

    // The declaration block of the first rule whose selector list targets `.me-shell ::deep <selector>`.
    private static string RuleFor(string css, string selector)
    {
        int at = css.IndexOf($".me-shell ::deep {selector}", StringComparison.Ordinal);
        while (at > 0)
        {
            int open = css.IndexOf('{', at);
            int close = open < 0 ? -1 : css.IndexOf('}', open);
            Assert.True(open > 0 && close > open, $"no declaration block for '{selector}' in FeedPage.razor.css");
            var block = css.Substring(open, close - open);
            if (block.Contains("flex", StringComparison.Ordinal)) return block;
            at = css.IndexOf($".me-shell ::deep {selector}", close, StringComparison.Ordinal);
        }
        return string.Empty;
    }

    private static string Between(string s, string a, string b)
    {
        int i = s.IndexOf(a, StringComparison.Ordinal);
        int j = i < 0 ? -1 : s.IndexOf(b, i + a.Length, StringComparison.Ordinal);
        Assert.True(i >= 0 && j > i, $"'{a}'…'{b}' block not found in FeedPage.razor");
        return s.Substring(i, j - i);
    }

    private static string ReadRazor() => ReadWebFile("FeedPage.razor");

    private static string ReadCss() => ReadWebFile("FeedPage.razor.css");

    private static string ReadWebFile(string name)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!,
            "src", "Web", "FlowOS.Web", "Components", "Pages", "Student", name));
    }
}
