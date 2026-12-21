using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #4013 — .lp-footer-links held nine links in a single `display: flex` row with no flex-wrap.
// The PARENT .lp-footer-inner has flex-wrap:wrap, but flex-wrap does not inherit, so it only
// wraps the three top-level blocks (brand / links-nav / copyright) around .lp-footer-links as
// one unit — it never made the nav's own nine children wrap. On a narrow viewport the
// non-wrapping row is wider than the page, forcing horizontal scroll on the whole landing page.
public sealed class LandingFooterLinksWrapCssGuardTests
{
    [Fact]
    public void FooterLinks_Wrap_SoTheyNeverForceHorizontalScroll()
    {
        var body = Rule(ReadLandingLayoutCss(), @"\.lp-footer-links\s*\{");
        Assert.Contains("flex-wrap: wrap", body);
    }

    // #8387 — /p/{slug} opens on a full-screen photo with its own transparent header, so the layout's sticky
    // banner steps aside for a page that renders that hero.
    [Fact]
    public void Banner_StepsAside_ForAPageThatRendersTheHero()
    {
        var body = Rule(ReadLandingLayoutCss(), @"\.lp-root:has\(\.pub-hero-screen\)\s+\.lp-nav\s*\{");
        Assert.Contains("display: none", body);
    }

    // #9876 (D52-K14 B3) — with a booking panel open (fixed, 456px at the right edge from 64rem) the footer narrows beside it like the page does,
    // so the panel never covers its right-hand column.
    [Fact]
    public void Footer_StepsAsideOfTheBookingPanel_ByTheSameOffsetAsThePage()
    {
        var css = ReadLandingLayoutCss();
        var body = Rule(css, @"\.lp-root:has\(\.pub-desk--panel\)\s+\.lp-footer\s*\{");
        Assert.Contains("margin-right: 456px", body);
        Assert.Contains("min-width: 64rem", css);
    }

    // #11998 (board DeskLandingFooter) — from 1024px the line takes the groups' place: the groups are not displayed there, and the line is not
    // displayed below it, so a visitor never sees the same link twice.
    [Fact]
    public void DesktopLine_ReplacesTheGroups_From1024px()
    {
        var css = ReadLandingLayoutCss();
        Assert.Contains("display: none", Rule(css, @"(?<![\w-])\.lp-footer-line\s*\{"));
        var desk = Regex.Match(css, @"@media \(min-width: 1024px\) \{(?<body>(?:(?!@media)[\s\S])*?\.lp-footer-line \{[^}]*\}[\s\S]*?)\n\}");
        Assert.True(desk.Success, "the 1024px block of the footer line is missing");
        Assert.Matches(new Regex(@"\.lp-footer-links \{ display: none; \}"), desk.Groups["body"].Value);
        Assert.Matches(new Regex(@"\.lp-footer-line \{ grid-area: line; display: flex;"), desk.Groups["body"].Value);
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    // #6975 — the footer (and its .lp-footer-links wrap rule) moved to LandingLayout.razor.css.
    private static string ReadLandingLayoutCss()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(dir!, "src", "Web", "FlowOS.Web", "Components", "Layout", "LandingLayout.razor.css")));
        return Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
