using System.Text.RegularExpressions;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Web;

namespace FlowOS.Tests.Component;

// #4770 / component-canon §6a-gesture — the ring gained two more triggers for the SAME ratchet: ←/→ on
// the tablist root, and a swipe / horizontal wheel recognised in js/flow-ring.js and reported to the
// component as a direction. What is asserted here is that all of them move exactly ONE cell and land on
// GoPrev/GoNext, because §6a-group's exit cell sits at the wrap seam and is only one step away for as
// long as that stays true.
public sealed class FlowRingGestureTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<FlowRingItem> Three =
    [
        new("a", "Альфа"),
        new("b", "Бета"),
        new("c", "Гамма"),
    ];

    private (IRenderedComponent<FlowRing> Cut, List<string> Activated) RenderRing(
        IReadOnlyList<FlowRingItem> items, string activeId)
    {
        var activated = new List<string>();
        var cut = Render<FlowRing>(ps => ps
            .Add(p => p.Items, items)
            .Add(p => p.ActiveId, activeId)
            .Add(p => p.OnActivate, (string id) => activated.Add(id)));
        return (cut, activated);
    }

    [Fact]
    public void ArrowRight_RatchetsToNext()
    {
        var (cut, activated) = RenderRing(Three, "a");

        cut.Find(".fr").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        Assert.Equal(["b"], activated);
    }

    [Fact]
    public void ArrowLeft_RatchetsToPrev_AndWrapsThroughTheSeam()
    {
        // From the first cell, prev wraps to the last — the same wrap the peek tap takes, which is what
        // makes §6a-group's parent cell one step away from either end.
        var (cut, activated) = RenderRing(Three, "a");

        cut.Find(".fr").KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });

        Assert.Equal(["c"], activated);
    }

    [Fact]
    public void OtherKeys_DoNotRatchet()
    {
        // The root is focusable, so it sees every key pressed while the ring holds focus. Only the two
        // arrows are the ratchet's; Tab in particular must stay the browser's.
        var (cut, activated) = RenderRing(Three, "a");
        var root = cut.Find(".fr");

        foreach (var key in new[] { "Tab", "Enter", " ", "ArrowUp", "ArrowDown", "Home", "a" })
            root.KeyDown(new KeyboardEventArgs { Key = key });

        Assert.Empty(activated);
    }

    [Fact]
    public async Task Gesture_MovesExactlyOneCell_InEitherDirection()
    {
        // Ratchet is what js/flow-ring.js calls, once per recognised gesture. It takes a DIRECTION and
        // nothing else: there is no distance, no velocity and no position in the contract, which is the
        // mechanical reason a fling cannot cross several cells and skip the seam.
        var (cut, activated) = RenderRing(Three, "b");

        await cut.InvokeAsync(() => cut.Instance.Ratchet(1));
        Assert.Equal(["c"], activated);

        activated.Clear();
        await cut.InvokeAsync(() => cut.Instance.Ratchet(-1));
        Assert.Equal(["a"], activated);
    }

    [Fact]
    public async Task Gesture_OnARingWithNowhereToGo_DoesNothing()
    {
        var (cut, activated) = RenderRing([new FlowRingItem("only", "Єдина")], "only");

        await cut.InvokeAsync(() => cut.Instance.Ratchet(1));
        cut.Find(".fr").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        Assert.Empty(activated);
    }

    [Fact]
    public void Root_IsFocusable_SoTheArrowsHaveSomewhereToLand()
    {
        // The handler is on the ROOT rather than on the peek buttons on purpose: the track carries
        // @key="_ratchet" and is rebuilt on every move, so a focused peek does not survive the gesture it
        // just made and a second arrow press would reach nothing.
        var (cut, _) = RenderRing(Three, "a");

        Assert.Equal("0", cut.Find(".fr").GetAttribute("tabindex"));
    }

    [Fact]
    public void Ring_LeavesVerticalPanningToTheFeed()
    {
        // §6a-gesture's load-bearing half, and the one that is invisible when it breaks: the ring is
        // pinned across the top of a scrolling drum (§6a-edge), so `touch-action: none` here would trap
        // the page's scroll at the top of the feed while the ring itself still looked correct.
        var css = ReadFlowRingCss();
        var body = Rule(css, @"(?m)^\.fr");

        Assert.Contains("touch-action: pan-y", body);
        Assert.DoesNotContain("touch-action: none", css);
    }

    [Fact]
    public void GestureModule_Exists_WhereTheComponentImportsIt()
    {
        Assert.True(File.Exists(Path.Combine(WebRoot(), "wwwroot", "js", "flow-ring.js")));
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(m.Success, $"No rule matching {selectorPattern}");
        return m.Groups["body"].Value;
    }

    private static string ReadFlowRingCss() =>
        File.ReadAllText(Path.Combine(WebRoot(), "Components", "Shared", "FlowRing.razor.css"));

    private static string WebRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return Path.Combine(dir!, "src", "Web", "FlowOS.Web");
    }
}
