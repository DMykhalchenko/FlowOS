// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #10571, #10572 — the frame of /platform/* (PlatformLayout) hands its content area's height down to a list page, at every width,
/// and with the rail on it keeps the page a block beside the tree instead of a fixed side panel.
///
/// Both defects were one stylesheet read wrongly, and neither one failed a build: the height chain of a list page sat inside
/// `@media (min-width: 768px)`, so a phone had no height to hand down and the page's scroller shrank to 180 px (#10571); and the
/// rail's rule that turns every open `.fmd-detail` into a fixed 520 px panel reached the page (#10572), which left the list a column
/// of 496 px and its rows 40 px wide. The guard reads each declaration out of the RULE BLOCK of its own selector, inside the
/// at-rule it must (or must not) be in — a flat text search would be satisfied by the same text in another block.
/// </summary>
public sealed class PlatformFrameHeightChainGuardTests
{
    private const string Css = "src/Web/FlowOS.Web.UI/Components/Layout/PlatformLayout.razor.css";
    private const string ListFrame = ".plf:has(.flow-list-page)";
    private const string Rail = ".flow-shell--rail .plf ::deep .fmd.fmd-detail-open";

    [Theory]
    [InlineData(ListFrame + " ::deep .fmd", "height: 100%")]
    [InlineData(ListFrame + " ::deep .fmd > .fmd-detail", "display: flex")]
    [InlineData(ListFrame + " ::deep .fmd > .fmd-detail", "flex-direction: column")]
    [InlineData(ListFrame + " ::deep .fmd > .fmd-detail", "min-height: 0")]
    [InlineData(ListFrame + " ::deep .fmd-detail-body", "flex: 1 1 auto")]
    [InlineData(ListFrame + " .plf-body", "flex: 1 1 auto")]
    [InlineData(ListFrame + " .plf-body", "display: flex")]
    [InlineData(".plf-body ::deep .flow-list-page", "flex: 1 1 auto")]
    public void TheHeightChainOfAListPage_IsNotBehindAMinWidth(string selector, string declaration)
    {
        var block = Rule(string.Empty, selector);

        Assert.True(
            block.Contains(declaration, StringComparison.Ordinal),
            $"`{selector}` must carry `{declaration}` OUTSIDE any @media: the frame hands the page its height at phone width too (#10571).");
    }

    /// <summary>
    /// A page that is not a list scrolls as a whole in the content area, so its frame is as tall as the page. At `height: 100%` the frame kept the height of the area while the
    /// page overflowed it, and the content area's reserve for the dock and its fade (its padding-bottom) lay after the frame's box and not after the page: the end of every such page
    /// came to rest under the fade on a phone (measured 2026-11-26: the studio card, a 576 px frame under 1032 px of content, its last line below the fade's top).
    /// </summary>
    [Fact]
    public void AFrameOfAPageThatIsNotAList_IsAsTallAsThePage()
    {
        var block = Rule(string.Empty, ".plf:not(:has(.flow-list-page))");

        Assert.Contains("height: auto", block, StringComparison.Ordinal);
        Assert.Contains("height: 100%", Rule(string.Empty, ".plf"), StringComparison.Ordinal);
    }

    [Fact]
    public void OnAPhone_TheDetailTakesTheHeightOfTheFrame()
    {
        var block = Rule("@media (max-width: 767.98px)", ListFrame + " ::deep .fmd > .fmd-detail");

        Assert.Contains("flex: 1 1 auto", block, StringComparison.Ordinal);
    }

    [Fact]
    public void WithTheRailOn_ThePageIsNotTheShellsFixedSidePanel()
    {
        var pad = Rule("@media (min-width: 1024px)", Rail);
        var pane = Rule("@media (min-width: 1024px)", Rail + ".fmd-detail-open > .fmd-detail");

        Assert.Contains("padding-right: 0", pad, StringComparison.Ordinal);
        Assert.Contains("position: relative", pane, StringComparison.Ordinal);
        Assert.Contains("inset: auto", pane, StringComparison.Ordinal);
        Assert.Contains("width: auto", pane, StringComparison.Ordinal);
        Assert.Contains("margin: 0", pane, StringComparison.Ordinal);
    }

    /// <summary>The control for the theory above: the reader must be able to say NO, or "it is not behind a min-width" proves nothing.</summary>
    [Fact]
    public void TheBlockReader_CanTellAnOutsideRuleFromOneInsideAMediaQuery()
    {
        // The pre-fix shape: the height chain lived in the min-width block. The reader must not find it at the top level any more,
        // and must find a rule that is genuinely there under its own at-rule.
        Assert.False(
            Blocks().Any(b => b.AtRule.StartsWith("@media (min-width: 768px)", StringComparison.Ordinal) && b.Selector == ListFrame + " ::deep .fmd" && b.Body.Contains("height: 100%", StringComparison.Ordinal)),
            "the list frame's `height: 100%` is back behind `@media (min-width: 768px)` — a phone has no height again (#10571).");
        Assert.NotEmpty(Rule("@media (min-width: 768px)", ".plf ::deep .fmd.fmd-detail-open > .fmd-master"));
        Assert.Throws<Xunit.Sdk.TrueException>(() => Rule(string.Empty, ".plf-no-such-selector"));
    }

    private static string Rule(string atRule, string selector)
    {
        var found = Blocks().Where(b => b.AtRule == atRule && b.Selector == selector).ToList();
        Assert.True(found.Count > 0, $"no rule `{selector}` {(atRule.Length == 0 ? "at the top level" : "inside " + atRule)} in {Css} — the guard cannot read what it asserts on.");
        return string.Join('\n', found.Select(b => b.Body));
    }

    private sealed record Block(string AtRule, string Selector, string Body);

    /// <summary>Every rule of the file, tagged with the at-rule it sits in ("" at the top level). One level of nesting is all the file has.</summary>
    private static List<Block> Blocks()
    {
        var css = File.ReadAllText(Path.Combine(RepoRoot(), Css.Replace('/', Path.DirectorySeparatorChar)));
        css = Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var result = new List<Block>();
        var top = css;
        foreach (Match media in Regex.Matches(css, @"(?<head>@media[^{]+)\{(?<inner>(?:[^{}]*\{[^{}]*\})*[^{}]*)\}", RegexOptions.Singleline))
        {
            var head = Regex.Replace(media.Groups["head"].Value.Trim(), @"\s+", " ");
            foreach (Match rule in Regex.Matches(media.Groups["inner"].Value, @"(?<sel>[^{}]+)\{(?<body>[^{}]*)\}"))
                result.Add(new Block(head, Normalise(rule.Groups["sel"].Value), rule.Groups["body"].Value));
            top = top.Replace(media.Value, string.Empty, StringComparison.Ordinal);
        }

        foreach (Match rule in Regex.Matches(top, @"(?<sel>[^{}]+)\{(?<body>[^{}]*)\}"))
            result.Add(new Block(string.Empty, Normalise(rule.Groups["sel"].Value), rule.Groups["body"].Value));

        return result;
    }

    private static string Normalise(string selector) => Regex.Replace(selector.Trim(), @"\s+", " ");

    private static string RepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
