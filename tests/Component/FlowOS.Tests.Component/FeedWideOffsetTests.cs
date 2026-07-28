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

    private static string Between(string s, string a, string b)
    {
        int i = s.IndexOf(a, StringComparison.Ordinal);
        int j = i < 0 ? -1 : s.IndexOf(b, i + a.Length, StringComparison.Ordinal);
        Assert.True(i >= 0 && j > i, $"'{a}'…'{b}' block not found in FeedPage.razor");
        return s.Substring(i, j - i);
    }

    private static string ReadRazor()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!,
            "src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "FeedPage.razor"));
    }
}
