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
        // The edge-fade is preserved — but as a .fr::after overlay that paints over the peek labels,
        // leaving the plate background opaque. It must fade to transparent through the centred active
        // cell (so the active label + count badge are untouched).
        //
        // #2975 — the overlay's EDGE colour is `--paper`, not `--paper-1`. The band background is now a
        // gradient that arrives at the page tone by its own edge, so an overlay still painting `--paper-1`
        // there would repaint the hard edge back on top of the gradient. `var(--paper)` is asserted with
        // its closing paren because `var(--paper-1)` would otherwise satisfy a bare `--paper` substring.
        var css = ReadFlowRingCss();
        Assert.Contains(".fr::after", css);
        var overlay = Rule(css, @"\.fr::after\s*\{");
        Assert.Contains("var(--paper)", overlay);
        Assert.DoesNotContain("--paper-1", overlay);
        Assert.Contains("transparent", overlay);
    }

    // #2975 — the counterpart of the two no-mask guards. Those alone are satisfied by a FLAT opaque fill,
    // which is what #2959 shipped and what left the plates ending in a hard tonal edge (§0.2 forbids a
    // stroke drawn in tone). Occlusion and dissolution are both required, so both are asserted: opaque
    // (no mask, above) AND a gradient that reaches the page tone (here).
    [Theory]
    [InlineData("FlowRing.razor.css", @"\.fr\s*\{")]
    [InlineData("FlowFeedToolbar.razor.css", @"\.ftb\s*\{")]
    public void Plate_DissolvesIntoThePageTone_ViaAnOpaqueGradient(string file, string selector)
    {
        var body = Rule(ReadCss(file), selector);
        Assert.Contains("linear-gradient", body);
        Assert.Contains("var(--paper)", body);
        Assert.Contains("var(--paper-1)", body);
    }

    // The hairline belongs to FlowRing and fades at its ends. It used to be an identical `border-bottom`
    // in BOTH consumers, which is why it could not fade — a border has no ends to taper (#2975).
    [Fact]
    public void RingHairline_LivesOnTheRing_AndFadesAtItsEnds()
    {
        var css = ReadFlowRingCss();
        Assert.Contains(".fr::before", css);
        var hairline = Rule(css, @"\.fr::before\s*\{");
        Assert.Contains("linear-gradient", hairline);
        Assert.Contains("transparent", hairline);

        foreach (var consumer in new[] { "FeedPage.razor.css", "SettingsShell.razor.css" })
            Assert.DoesNotContain("border-bottom", RuleForRingIn(consumer));
    }

    private static string RuleForRingIn(string consumerFile)
    {
        var path = consumerFile == "FeedPage.razor.css"
            ? Path.Combine("Components", "Pages", "Student", consumerFile)
            : Path.Combine("Components", "Shared", consumerFile);
        return Rule(ReadCssAt(path), @"\.(me-shell|ss)\s*::deep\s*\.fr\s*\{");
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

    private static string ReadCss(string fileName) => ReadCssAt(Path.Combine("Components", "Shared", fileName));

    private static string ReadCssAt(string relativePath)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        var css = File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web", relativePath));
        // Strip comments — these guards assert on DECLARATIONS, and the comments here legitimately
        // explain WHY there is no mask (the word "mask" in prose must not read as a mask declaration).
        return Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
