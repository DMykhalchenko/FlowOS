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
        var css = File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web", "Components", "Layout", "LandingLayout.razor.css"));
        return Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
