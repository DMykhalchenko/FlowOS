using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #3314 — the day-panel lists a day's classes as feed rows and its markup states they obey the FlowFeedItem
// §6 row law (centred row = «зараз» focus at full opacity + take-lit line, rows above/below recede by
// opacity + the line's width). But .fcal-panel-item carried only a static border-bottom hairline: no focus
// row existed at all — every class looked equally active. The treatment did not exist, so no animation could
// fail. This guard reads the CSS source and asserts the row drives the shared scroll-driven depth/line
// keyframes (as .fcal-week-item already does), so the focus curve cannot be silently dropped again.
// Mirrors CalendarStickyHeaderCssGuardTests' CSS-source-guard pattern.
public sealed class CalendarDayPanelFocusCssGuardTests
{
    [Fact]
    public void PanelRow_DrivesTheDepthCurve_OffTheViewScrollTimeline()
    {
        var body = Rule(ReadShared("FlowCalendar.razor.css"), @"\.fcal-panel-item\s*\{");
        // The «зараз» opacity spread is the shared fcal-depth keyframes on a view(block) timeline — the same
        // law .fcal-week-item and the feed's .fd-item carry. A bare border-bottom (the #3314 bug) has none.
        Assert.Matches(new Regex(@"^fcal-depth\b"), Declaration(body, "animation"));
        Assert.Contains("view(block)", Declaration(body, "animation-timeline"));
    }

    [Fact]
    public void PanelRow_LightsAConvergingLine_AtTheScrollportCentre()
    {
        var css = ReadShared("FlowCalendar.razor.css");
        var after = Rule(css, @"\.fcal-panel-item::after\s*\{");
        // The row's own hairline is the perspective line: fcal-line keyframes light it to --take + glow at
        // centre and shorten it as the row recedes — driven by the same view() timeline, not a static border.
        Assert.Matches(new Regex(@"^fcal-line\b"), Declaration(after, "animation"));
        Assert.Contains("view(block)", Declaration(after, "animation-timeline"));
        // FlowCard's own static row line must be suppressed inside the panel, so only the lit line shows.
        Assert.Matches(new Regex(@"\.fcal-panel-body\s+::deep\s+\.fc-card::after\s*\{[^}]*display:\s*none"), css);
    }

    [Fact]
    public void PanelRow_FallsBackToAStaticSeparator_WithoutScrollTimelineSupport()
    {
        var css = ReadShared("FlowCalendar.razor.css");
        // Without view() support, `animation: fcal-depth both` with no timeline would fill to the receded
        // keyframe and fade every row — so a fallback must reset the row to opacity:1 and a full-width line.
        var supports = Regex.Match(css, @"@supports not \(animation-timeline: view\(\)\)\s*\{(?<b>.*?)\n\}", RegexOptions.Singleline);
        Assert.True(supports.Success, "no @supports-not fallback — a browser without view() would fade every panel row.");
        Assert.Matches(new Regex(@"\.fcal-panel-item\s*\{[^}]*opacity:\s*1"), supports.Groups["b"].Value);

        var reduced = Regex.Match(css, @"@media \(prefers-reduced-motion: reduce\)\s*\{(?<b>.*?)\n\}", RegexOptions.Singleline);
        Assert.True(reduced.Success, "no reduced-motion fallback for the panel rows.");
        Assert.Matches(new Regex(@"\.fcal-panel-item\s*\{[^}]*opacity:\s*1"), reduced.Groups["b"].Value);
    }

    private static string Declaration(string ruleBody, string property)
    {
        var m = Regex.Match(ruleBody, @"(?<![\w-])" + property + @"\s*:\s*(?<v>[^;]+);");
        Assert.True(m.Success, $"'{property}' not found in rule");
        return m.Groups["v"].Value.Trim();
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }

    private static string ReadShared(string fileName) =>
        StripComments(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", fileName)));

    private static string StripComments(string css) =>
        Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
}
