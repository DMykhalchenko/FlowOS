using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #2962 — the calendar's period+toggle header is sticky (FlowCalendar .fcal-header, #2938). Two defects
// this guards, both confirmed live on the week view:
//  (1) SHIFT — sticky top:0 only pins to the top of the STILL-PADDED scroller, so the header travelled
//      ~16px through .flow-content's padding-top before settling. The calendar needs the same flush rule
//      the feed (.me-feed) and settings (.ss) rings already have — .flow-content:has(.cal-shell) zeroes
//      the top padding — and .cal-shell itself must carry no top padding above its sticky header.
//  (2) BLEED — .fcal-week carried a TOP transparent mask-fade (…transparent, #000 28px…) that ghosted
//      rows scrolling up under the now-opaque pinned header. The mask must be bottom-roll-off only.
// Mirrors SettingsRingFlushTests' CSS-source-guard pattern.
public sealed class CalendarStickyHeaderCssGuardTests
{
    [Fact]
    public void WeekList_HasNoTopMaskFade_SoRowsVanishCleanlyUnderThePinnedHeader()
    {
        var body = Rule(ReadShared("FlowCalendar.razor.css"), @"\.fcal-week\s*\{");
        var mask = Declaration(body, "mask");
        // No top transparent-fade: the gradient must not START transparent (that is the ghost band that
        // sat under the pinned header). A bottom-only roll-off starts opaque.
        Assert.DoesNotMatch(new Regex(@"linear-gradient\(\s*to bottom\s*,\s*transparent"), mask);
        // Bottom roll-off kept.
        Assert.Contains("100% - 72px", mask);
    }

    [Fact]
    public void CalendarScroller_ZeroesTopPadding_SoTheStickyHeaderPinsFlush()
    {
        var body = Rule(ReadAppCss(), @"\.flow-content:has\(\.cal-shell\)");
        Assert.Contains("padding-top: 0", body);
    }

    [Fact]
    public void CalShell_HasNoTopPadding_AboveItsStickyHeader()
    {
        var body = Rule(ReadCalendarPageCss(), @"\.cal-shell\s*\{");
        var padding = Declaration(body, "padding");
        // Shorthand top value must be 0 (e.g. "0 var(--space-3) var(--space-4)").
        Assert.Matches(new Regex(@"^\s*0(\s|$)"), padding);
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

    private static string ReadCalendarPageCss() =>
        StripComments(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "CalendarPage.razor.css")));

    private static string ReadAppCss() =>
        StripComments(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "app.css")));

    private static string StripComments(string css) =>
        Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
}
