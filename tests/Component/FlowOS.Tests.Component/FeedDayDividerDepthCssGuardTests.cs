// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #5947 — the day divider belongs to the content, so it recedes with it.
//
// `.fd-day` is a SIBLING of `.fd-item`, and it used to carry neither the view-timeline nor the
// animation — so it sat at opacity 1 while the rows around it ran down to .68. Measured on a live
// host feed: 62 of 63 rows receded, every divider at full strength, `animation-name: none`. In the
// rim, where the drum deliberately quiets the content, the brightest thing on screen was the
// furniture. The same change deletes `.fd-day::after`: the date is a label now, and the row's own
// projection line is the feed's only line language.
//
// These are CSS-source guards for the same reason FeedTopOccluderCssGuardTests is one — the visual
// claim itself is measured live (probe-5947-divider-depth.js), but nothing in a component test can
// re-run a scroll-timeline, and a source guard is what stops the declaration being dropped later by
// someone who reads `.fd-day` as decoration.
public sealed class FeedDayDividerDepthCssGuardTests
{
    [Fact]
    public void DayDivider_RidesTheSameDepthLadderAsTheRows()
    {
        var body = Rule(ReadFeedPageCss(), @"\.fd-day\s*\{");

        // The row's own declarations, on the divider: same timeline name, same keyframes, same range.
        Assert.Contains("view-timeline: --fd-row", body);
        Assert.Contains("animation: fd-depth", body);
        Assert.Contains("animation-timeline: --fd-row", body);
    }

    [Fact]
    public void DayDivider_DrawsNoLineOfItsOwn()
    {
        var css = ReadFeedPageCss();

        // The positive half, in the same test (verify gate 3): a regex that finds nothing proves
        // nothing on its own — the ROW's line must still be found by the identical pattern, or this
        // assertion is passing because the instrument is broken rather than because the rule is gone.
        Assert.Contains(".fd-item::after", css);
        Assert.DoesNotContain(".fd-day::after", css);
    }

    // §6a-ink: entering a depth ladder makes this a ladder host, and inside a ladder there is exactly
    // one legal neutral text ink. This is arithmetic, not taste — at the .68 floor `--sumi-3` would
    // need alpha .997 to hold AA, so a receding divider that kept it would be unreadable at the rim.
    [Fact]
    public void DayDivider_TakesTheOnlyInkThatSurvivesTheLadder()
    {
        var body = Rule(ReadFeedPageCss(), @"\.fd-day\s*\{");

        Assert.Contains("var(--sumi)", body);
        Assert.DoesNotContain("var(--sumi-3)", body);
    }

    // Both static branches flatten the ladder rather than removing it, so the divider must take the
    // rows' static mark in each. Left at 1 there, the inversion would survive in exactly the two
    // branches whose readers cannot scroll a row to centre to escape it.
    [Theory]
    [InlineData(@"@supports not \(animation-timeline: view\(\)\)")]
    [InlineData(@"@media \(prefers-reduced-motion: reduce\)")]
    public void DayDivider_TakesTheRowsStaticMark_InEveryFlattenedBranch(string atRulePattern)
    {
        var branch = AtRule(ReadFeedPageCss(), atRulePattern);

        Assert.Matches(@"\.fd-item\s*\{[^}]*opacity:\s*\.68", branch);
        Assert.Matches(@"\.fd-day\s*\{[^}]*animation:\s*none[^}]*opacity:\s*\.68", branch);
    }

    // The living stream (#3334) is even-weight by design — there is no ladder to join, so the divider
    // does not recede there either. Receding it would be the inversion inside out.
    [Fact]
    public void DayDivider_DoesNotRecede_InTheEvenWeightStream()
    {
        var body = Rule(ReadFeedPageCss(), @"\.fd--stream\s+\.fd-day\s*\{");

        Assert.Contains("animation: none", body);
        Assert.Contains("opacity: 1", body);
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    // An at-rule body holds nested rules, so it cannot be matched with `[^}]*` — balance the braces.
    private static string AtRule(string css, string atRulePattern)
    {
        var m = Regex.Match(css, atRulePattern + @"\s*\{");
        Assert.True(m.Success, $"at-rule '{atRulePattern}' not found");

        var start = m.Index + m.Length;
        var depth = 1;
        for (var i = start; i < css.Length; i++)
        {
            if (css[i] == '{') depth++;
            else if (css[i] == '}' && --depth == 0) return css[start..i];
        }

        Assert.Fail($"at-rule '{atRulePattern}' is not closed");
        return string.Empty;
    }

    private static string ReadFeedPageCss()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        var css = File.ReadAllText(Path.Combine(
            dir!, "src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "FeedPage.razor.css"));

        // These guards assert on DECLARATIONS. The comments legitimately describe what was removed —
        // the prose naming `.fd-day::after` must not read as the rule still being there.
        return Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
