using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// Guard for #1906: page-level accent/error colors must resolve through a CSS custom property so
// they flip with [data-theme] — a hardcoded hex bypasses the token and stays fixed across themes.
public sealed class ThemeTokenCssGuardTests
{
    [Theory]
    [InlineData("Account", "SignInPage")]
    // #3056 — RegisterPage dropped: the page renders no markup (a redirect to the unified sign-in
    // screen), so its stylesheet was dead and has been deleted. SignInPage above IS the register surface.
    [InlineData("Account", "ResetPasswordPage")]
    [InlineData("Account", "VerifyEmailPage")]
    public void AccountPages_ErrorColor_UsesRoseInkToken(string area, string page)
    {
        var css = ReadPageCss(area, page);

        // #3590 — the TEXT twin, not the base tone. --rose is 4.33:1 in light and 3.23:1 in DARK against the
        // paper family, so an error message painted in it was under AA exactly when someone was stuck.
        // --rose stays the fill/line tone (--rose-lo, --rose-line, --rz-danger derive from it).
        Assert.Contains("color: var(--rose-ink,", css);
        Assert.DoesNotContain("color: var(--rose)", css);
        Assert.DoesNotContain("color: var(--rose,", css);
        Assert.DoesNotContain("color: #b42318;", css);
    }

    [Fact]
    public void PlatformContentPublicPage_CtaInk_UsesInkOnTakeToken()
    {
        var css = ReadPageCss("Public", "PlatformContentPublicPage");
        var rule = ExtractRuleBlock(css, ".pub-cta");
        Assert.Contains("var(--ink-on-take,", rule);
    }

    [Fact]
    public void AppCss_StatusBadges_UseRoseInkToken()
    {
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "app.css"));

        // #3590 — the badge's LABEL takes --rose-ink; its tinted plane is unaffected and stays a literal
        // rgba wash. Both halves are asserted so a future edit cannot satisfy this by dropping the label
        // colour altogether.
        var noShowRule = ExtractRuleBlock(css, ".flow-status-badge-no-show");
        Assert.Contains("var(--rose-ink,", noShowRule);

        var failedRule = ExtractRuleBlock(css, ".flow-status-badge-failed");
        Assert.Contains("var(--rose-ink,", failedRule);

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

    // Guard for #5150: Chromium paints a native select's dropdown from the owner element's USED
    // background-color, not from `color-scheme`. Canon §2 strips the control to a line
    // (`background: none`), which hands the popup a transparent colour and produced a white plate under
    // dark-theme text. The cure has to live on `option` — an opaque background on the `select` itself is
    // the box §2 forbids — so both halves are asserted together: delete either and the defect is back.
    [Fact]
    public void RadzenTheme_NativeSelectOptions_CarryTokenColours()
    {
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "radzen-theme.css"));

        var rule = ExtractRuleBlock(css, "select option");
        Assert.Contains("background-color: var(--paper-1)", rule);
        Assert.Contains("color: var(--sumi)", rule);
    }

    [Fact]
    public void FlowTimeField_KeepsTheLineControl_SoTheOptionRuleStaysTheFix()
    {
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowTimeField.razor.css"));

        var rule = ExtractRuleBlock(css, ".ftf-sel select");
        Assert.Contains("background: none", rule);
        Assert.DoesNotContain("background-color:", rule);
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
