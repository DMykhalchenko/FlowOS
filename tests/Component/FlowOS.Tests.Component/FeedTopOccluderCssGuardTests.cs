using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #2959 — the pinned feed-top plates are sticky OCCLUDERS over the scrolling drum (FeedPage /
// SettingsShell make .fr sticky + --paper-1; FeedPage pins .ftb below it). A `mask` on the
// background-carrying plate itself fades that opaque background at the edges, so the rows scrolling
// underneath — client avatars, the row :hover highlight — bleed THROUGH the band at the sides
// (#2936/#2940 made .fr opaque but left this mask on, so the bleed survived). The band background must
// stay fully opaque; the ring's label edge-fade lives on a separate .fr::after overlay (paints the band
// colour over the peek labels), never a mask on the plate. Mirrors SettingsRingFlushTests' CSS-source
// guard pattern (cdpshot cannot reproduce the dense-scroll bleed on the empty local demo feed).
public sealed class FeedTopOccluderCssGuardTests
{
    [Fact]
    public void RingPlate_HasNoMask_SoItOccludesSolidly()
    {
        var body = Rule(ReadFlowRingCss(), @"\.fr\s*\{");
        Assert.DoesNotContain("mask", body);
    }

    [Fact]
    public void RingLabelFade_IsAnOverlay_NotAMaskOnThePlate()
    {
        // The edge-fade is preserved — but as a .fr::after overlay that paints the band colour over the
        // peek labels, leaving the plate background opaque. It must fade to transparent through the
        // centred active cell (so the active label + count badge are untouched).
        var css = ReadFlowRingCss();
        Assert.Contains(".fr::after", css);
        var overlay = Rule(css, @"\.fr::after\s*\{");
        Assert.Contains("--paper-1", overlay);
        Assert.Contains("transparent", overlay);
    }

    [Fact]
    public void SearchPlate_HasNoMask_SoItOccludesSolidly()
    {
        var body = Rule(ReadFlowFeedToolbarCss(), @"\.ftb\s*\{");
        Assert.DoesNotContain("mask", body);
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    private static string ReadFlowRingCss() => ReadCss("FlowRing.razor.css");
    private static string ReadFlowFeedToolbarCss() => ReadCss("FlowFeedToolbar.razor.css");

    private static string ReadCss(string fileName)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        var css = File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web", "Components", "Shared", fileName));
        // Strip comments — these guards assert on DECLARATIONS, and the comments here legitimately
        // explain WHY there is no mask (the word "mask" in prose must not read as a mask declaration).
        return Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
