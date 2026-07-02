using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// Guard for #1906: page-level accent/error colors must resolve through a CSS custom property so
// they flip with [data-theme] — a hardcoded hex bypasses the token and stays fixed across themes.
public sealed class ThemeTokenCssGuardTests
{
    [Theory]
    [InlineData("Account", "SignInPage")]
    [InlineData("Account", "RegisterPage")]
    [InlineData("Account", "ResetPasswordPage")]
    [InlineData("Account", "VerifyEmailPage")]
    public void AccountPages_ErrorColor_UsesRoseToken(string area, string page)
    {
        var css = ReadPageCss(area, page);
        Assert.Contains("color: var(--rose,", css);
        Assert.DoesNotContain("color: #b42318;", css);
    }

    [Fact]
    public void MediaLibraryPage_ErrorMessage_UsesRoseToken()
    {
        var css = ReadPageCss("Practitioner", "MediaLibraryPage");
        var rule = ExtractRuleBlock(css, ".ml-message--error");
        Assert.Contains("var(--rose,", rule);
        Assert.DoesNotContain("color: #a8472f;", rule);
    }

    [Fact]
    public void SpacesPage_PrimaryActionInk_UsesInkOnTakeToken()
    {
        var css = ReadPageCss("Practitioner", "SpacesPage");
        var rule = ExtractRuleBlock(css, ".sp-action-btn--primary");
        Assert.Contains("var(--ink-on-take,", rule);
        Assert.DoesNotContain("color: #fff;", rule);
    }

    [Fact]
    public void SchedulePage_TodayBadgeInk_UsesInkOnTakeToken()
    {
        var css = ReadPageCss("Practitioner", "SchedulePage");
        var rule = ExtractRuleBlock(css, ".sc-week-date--today");
        Assert.Contains("var(--ink-on-take,", rule);
        Assert.DoesNotContain("color: #fff;", rule);
    }

    [Fact]
    public void SchedulePage_WeekSlotPalette_UsesQualitativeSeriesTokens_NotSemanticOrRawHex()
    {
        var css = ReadPageCss("Practitioner", "SchedulePage");
        for (var i = 0; i < 5; i++)
        {
            var rule = ExtractRuleBlock(css, $".sc-week-slot--{i}");
            Assert.Contains($"var(--series-{i + 1},", rule);
        }

        // The week-view studio palette carries no inherent meaning (it just distinguishes N
        // columns) — it must not borrow --take/--ouchre, which are reserved for primary/secondary
        // action semantics elsewhere on this same page.
        Assert.DoesNotContain("var(--take,", ExtractRuleBlock(css, ".sc-week-slot--0"));
        Assert.DoesNotContain("var(--ouchre,", ExtractRuleBlock(css, ".sc-week-slot--1"));
    }

    [Fact]
    public void PlatformContentPublicPage_CtaInk_UsesInkOnTakeToken()
    {
        var css = ReadPageCss("Public", "PlatformContentPublicPage");
        var rule = ExtractRuleBlock(css, ".pub-cta");
        Assert.Contains("var(--ink-on-take,", rule);
    }

    [Fact]
    public void AppCss_StatusBadges_UseRoseToken()
    {
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "app.css"));

        var noShowRule = ExtractRuleBlock(css, ".flow-status-badge-no-show");
        Assert.Contains("var(--rose,", noShowRule);

        var failedRule = ExtractRuleBlock(css, ".flow-status-badge-failed");
        Assert.Contains("var(--rose,", failedRule);

        Assert.DoesNotContain("color: #b42318;", css);
    }

    [Fact]
    public void RadzenTheme_DefinesQualitativeSeriesTokens_ForBothLightAndDark()
    {
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "radzen-theme.css"));
        var occurrences = Regex.Matches(css, @"--series-1:\s*#[0-9a-fA-F]{6};").Count;
        Assert.Equal(2, occurrences); // one per theme block (light + dark)
    }

    private static string ReadPageCss(string area, string page)
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages",
            area, $"{page}.razor.css");
        Assert.True(File.Exists(path), $"{page}.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        var match = Regex.Match(css, @"(?<![\w.\-\]])" + Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found");
        return match.Groups["body"].Value;
    }

    private static string FindRepoRoot()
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
