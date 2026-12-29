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
        Assert.Contains("color: var(--rose-ink)", css);
        Assert.DoesNotContain("color: var(--rose)", css);
        Assert.DoesNotContain("color: var(--rose,", css);
        Assert.DoesNotContain("color: #b42318;", css);
    }

    [Fact]
    public void ContentPageView_CtaInk_UsesTheSharedCtaInkToken()
    {
        // The article both content routes render moved into ContentPageView (#9322); no literal fallback, the colour-literal ratchet counts it.
        var css = ReadPageCss("Public", "ContentPageView");
        var rule = ExtractRuleBlock(css, ".pub-cta");
        Assert.Contains("var(--cta-ink)", rule);
    }

    [Fact]
    public void AppCss_StatusBadges_UseRoseInkToken()
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css")));

        // #3590 — the badge's LABEL takes --rose-ink; its tinted plane is unaffected and stays a literal
        // rgba wash. Both halves are asserted so a future edit cannot satisfy this by dropping the label
        // colour altogether.
        var noShowRule = ExtractRuleBlock(css, ".flow-status-badge-no-show");
        Assert.Contains("var(--rose-ink)", noShowRule);

        var failedRule = ExtractRuleBlock(css, ".flow-status-badge-failed");
        Assert.Contains("var(--rose-ink)", failedRule);

        Assert.DoesNotContain("color: #b42318;", css);
    }

    [Fact]
    public void RadzenTheme_DefinesQualitativeSeriesTokens_ForBothLightAndDark()
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css")));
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
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css")));

        var rule = ExtractRuleBlock(css, "select option");
        Assert.Contains("background-color: var(--paper-1)", rule);
        Assert.Contains("color: var(--sumi)", rule);
    }

    [Fact]
    public void FlowTimeField_KeepsTheLineTrigger_NoBoxOnTheControl()
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowTimeField.razor.css")));

        var rule = ExtractRuleBlock(css, ".ftf-trigger");
        Assert.Contains("background: none", rule);
        Assert.DoesNotContain("background-color:", rule);
    }

    // Guard for #5316: on the root element, `:root` (light block) and `[data-theme="dark"]` (dark
    // block) tie at specificity (0,1,0) — dark won only because its block sits later in the file, so
    // a future reorder or a file split would silently flip every native form control to light with no
    // error and no other visible symptom. The fix gives dark's root-matching selector an explicit
    // `:root[data-theme="dark"]` at (0,2,0); this test fails the day that selector regresses back to
    // a bare `[data-theme="dark"]`, which is the only moment anyone would want to know.
    [Fact]
    public void RadzenTheme_DarkRootSelector_OutspecifiesLightRootSelector()
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css")));

        var lightSelectorList = ExtractSelectorListAfterMarker(css, "Washi token system — light");
        var darkSelectorList = ExtractSelectorListAfterMarker(css, "Washi token system — dark");

        // The light block's only selector that applies to <html> regardless of its data-theme
        // attribute is the bare `:root`; that is the one dark must outrank.
        var lightRootSelector = Assert.Single(lightSelectorList, s => s == ":root");

        var darkRootSelector = darkSelectorList.FirstOrDefault(s => s.Contains(":root"));
        Assert.True(darkRootSelector is not null,
            "dark theme block must carry a `:root`-qualified selector so it always outranks the " +
            "light block's plain `:root` on the root element, regardless of source order (#5316)");

        var lightSpecificity = SpecificityOf(lightRootSelector);
        var darkSpecificity = SpecificityOf(darkRootSelector!);
        Assert.True(darkSpecificity > lightSpecificity,
            $"dark root selector '{darkRootSelector}' ({darkSpecificity}) must outrank light's plain " +
            $"':root' ({lightSpecificity}) so dark wins by specificity, not by source order (#5316)");
    }

    private static List<string> ExtractSelectorListAfterMarker(string css, string marker)
    {
        var markerIndex = css.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(markerIndex >= 0, $"Marker comment containing '{marker}' not found");

        var commentEnd = css.IndexOf("*/", markerIndex, StringComparison.Ordinal);
        Assert.True(commentEnd >= 0, $"Unterminated comment after marker '{marker}'");

        var braceIndex = css.IndexOf('{', commentEnd);
        Assert.True(braceIndex >= 0, $"No rule block found after marker '{marker}'");

        var raw = css.Substring(commentEnd + 2, braceIndex - (commentEnd + 2));
        var selectorText = Regex.Replace(raw, @"/\*.*?\*/", "", RegexOptions.Singleline).Trim();

        return selectorText.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
    }

    private static int SpecificityOf(string selector)
    {
        // Simplified specificity: (a) IDs, (b) classes/attribute-selectors/pseudo-classes — enough to
        // order the simple compound selectors used in this file; no combinators or type selectors here.
        var ids = Regex.Matches(selector, @"#[\w-]+").Count;
        var classesAttrsPseudos = Regex.Matches(selector, @"\.[\w-]+|\[[^\]]*\]|:(?!:)[\w-]+").Count;
        return (ids * 100) + (classesAttrsPseudos * 10);
    }

    private static string ReadPageCss(string area, string page)
    {
        var path = WebSources.Resolve(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages",
            area, $"{page}.razor.css"));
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
