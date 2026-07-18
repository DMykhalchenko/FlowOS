using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #2263 — the settings switcher (FlowRing Variant=Settings, rendered by SettingsShell) must match the
// Стрічка feed ring (FeedPage.razor.css .me-shell ::deep .fr) in size and positioning: same cell width
// (no .fr--settings override) and the same flush-under-header/sticky/symmetric-padding treatment.
// Mirrors FeedRingFlushTests' CSS-source-guard pattern (cdpshot is unavailable on this host — see
// FeedRingFlushTests for the same rationale).
public sealed class SettingsRingFlushTests
{
    [Fact]
    public void SettingsVariant_DoesNotOverrideCellSize()
    {
        // Feed and settings cells share one width (#2263) — no per-variant --fr-step/flex-basis override
        // (a 150px value once widened the settings cells; guard it from coming back).
        var css = ReadFlowRingCss();
        Assert.DoesNotContain("150px", css);
        Assert.DoesNotContain("151px", css);
    }

    [Fact]
    public void SettingsRing_IsStickyFlushUnderHeader()
    {
        var body = Rule(ReadSettingsShellCss(), @"\.ss ::deep \.fr");
        Assert.Contains("position: sticky", body);
        Assert.Contains("top: 0", body);
    }

    [Fact]
    public void SettingsRing_UsesSameSymmetricPaddingAsFeedRing()
    {
        var settingsBody = Rule(ReadSettingsShellCss(), @"\.ss ::deep \.fr");
        var feedBody = Rule(ReadFeedPageCss(), @"\.me-shell ::deep \.fr");

        Assert.Equal(Declaration(feedBody, "padding-top"), Declaration(settingsBody, "padding-top"));
        Assert.Equal(Declaration(feedBody, "padding-bottom"), Declaration(settingsBody, "padding-bottom"));
    }

    // #2975 — the hairline is still there, it just stopped being written twice. It was the identical
    // `border-bottom` in SettingsShell and FeedPage, and a border cannot fade at its ends the way the
    // band around it now does, so it moved onto FlowRing as a gradient `.fr::before`. This test therefore
    // asserts the hairline EXISTS FOR the settings ring — not that this file declares it — which is what
    // it always meant. FeedTopOccluderCssGuardTests owns the shape of the line itself.
    [Fact]
    public void SettingsRing_HasHairlineSeparatorBelow()
    {
        var settingsBody = Rule(ReadSettingsShellCss(), @"\.ss ::deep \.fr");
        Assert.DoesNotContain("border-bottom", settingsBody);

        var ring = Rule(ReadFlowRingCss(), @"\.fr::before");
        Assert.Contains("var(--line-1)", ring);
        Assert.Contains("bottom: 0", ring);
    }

    // #2263 follow-up: sticky positioning alone only pins the ring to the top of its (still-padded)
    // scroll container — .flow-content's own padding-top left a visible gap above the ring even after
    // the sticky/symmetric-padding fix. .flow-content:has(.me-feed) already zeroes that padding for the
    // feed ring; .flow-content:has(.ss) must do the same for the settings ring.
    [Fact]
    public void FlowContent_ZeroesPaddingForSettingsRing_LikeItDoesForFeed()
    {
        var body = Rule(ReadAppCss(), @"\.flow-content:has\(\.ss\)");
        Assert.Contains("padding-top: 0", body);
        Assert.Contains("padding-left: 0", body);
        Assert.Contains("padding-right: 0", body);
    }

    private static string ReadAppCss()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web", "wwwroot", "css", "app.css"));
    }

    private static string Declaration(string ruleBody, string property)
    {
        var m = Regex.Match(ruleBody, property + @"\s*:\s*(?<v>[^;]+);");
        Assert.True(m.Success, $"'{property}' not found in rule");
        return m.Groups["v"].Value.Trim();
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    private static string ReadSettingsShellCss() => ReadCss("SettingsShell.razor.css", "Shared");
    private static string ReadFlowRingCss() => ReadCss("FlowRing.razor.css", "Shared");
    private static string ReadFeedPageCss() => ReadCss("FeedPage.razor.css", "Pages", "Student");

    private static string ReadCss(string fileName, params string[] subPath)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        var parts = new List<string> { dir!, "src", "Web", "FlowOS.Web", "Components" };
        parts.AddRange(subPath);
        parts.Add(fileName);
        return File.ReadAllText(Path.Combine(parts.ToArray()));
    }
}
