using System.Globalization;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #3571: the muted ink ladder shipped below WCAG AA. Measured live over CDP,
/// <c>--sumi-3</c> was 2.96:1 in light and 3.78:1 in dark against <c>--paper</c> — under the 4.5:1
/// normal-text floor, and in light under even the 3:1 UI-component floor — while being the standard
/// muted body ink in ~1800 call sites. <c>--take</c> was 3.60:1 in light and used as status TEXT.
///
/// This is a STATIC guard on purpose. The token file is checkable without a browser, so the rule
/// fails on values rather than on a screenshot nobody re-takes. Two facts, because the ladder can
/// break in two independent ways:
/// <list type="bullet">
///   <item>a text token's VALUE drifts below AA (<see cref="TextInkTokens_ClearAaOnEveryPaperSurface"/>);</item>
///   <item>a token that never clears AA is USED as a text colour (<see cref="NonTextInkTokens_AreNotUsedAsTextColour"/>).</item>
/// </list>
///
/// Not covered here, deliberately: a row-level <c>opacity</c> composites every ink beneath it and can
/// take an AA-clearing token under 2:1 (on /platform/legal a superseded row measured 1.55:1, #3553).
/// That is a composited value no static reader can see — the rule against it lives in
/// docs/ui/design-tokens.md, and only a live CDP pass can confirm it.
/// </summary>
public sealed class InkContrastGuardTests
{
    private const double AaNormalText = 4.5;

    /// <summary>Every surface a page can put text on. A token must clear AA on the LIGHTEST of them.</summary>
    private static readonly string[] PaperSurfaces = ["--paper", "--paper-1", "--paper-2", "--paper-3"];

    /// <summary>Tokens canon permits as text at body sizes — see docs/ui/design-tokens.md § Ink ladder.</summary>
    private static readonly string[] TextInkTokens = ["--sumi", "--sumi-2", "--sumi-3", "--take-ink"];

    /// <summary>
    /// Tokens that do not clear AA in at least one theme and are therefore NOT text colours.
    /// <c>--take</c> and its lighter siblings are fills, borders and glows; the text-safe green is
    /// <c>--take-ink</c> (#3393). <c>--sumi-4</c> is hairlines, disabled fills and decorative glyphs.
    /// </summary>
    private static readonly string[] NonTextInkTokens = ["--sumi-4", "--take", "--take-hi", "--take-dark"];

    /// <summary>
    /// Selectors that legitimately paint a non-text token onto <c>color</c>: a disabled control
    /// (explicitly exempt from WCAG 1.4.3), or a glyph carrying no information — a separator, a
    /// chevron, an icon, an avatar placeholder. Every entry is "<c>file|selector</c>". The list is
    /// meant to SHRINK: an addition needs a reason that fits one of those two categories.
    /// </summary>
    private static readonly HashSet<string> DecorativeOrDisabledAllowlist =
    [
        "wwwroot/css/radzen-theme.css|.flow-button.rz-button-primary[disabled]",
        "Components/Shared/FlowParticipants.razor.css|.fp-sep",
        "Components/Shared/FlowParticipants.razor.css|.fp-remove",
        "Components/Shared/FlowLanguageSwitcher.razor.css|.flow-lang-sep",
        "Components/Shared/SettingsShell.razor.css|.ss-li:disabled",
        "Components/Shared/FlowRing.razor.css|.fr-lkic",
        "Components/Shared/FlowLineField.razor.css|.lf-eye",
        "Components/Shared/FlowFeedToolbar.razor.css|.ftb-x",
        "Components/Shared/DisciplineGate.razor.css|.fitem--lk .lkic",
        "Components/Shared/PractitionerDetail.razor.css|.prd-row-go",
        "Components/Shared/Settings/StoredPaymentMethodsBody.razor.css|.spm-row-action:disabled",
        "Components/Shared/Settings/PrivacySettingsBody.razor.css|.prv-row-action:disabled",
        "Components/Shared/Settings/PaymentsSettingsBody.razor.css|.ps-row-action:disabled",
        "Components/Shared/Settings/NotificationsSettingsBody.razor.css|.ns-row-action:disabled",
        "Components/Pages/Public/ConversionFormPage.razor.css|.cf-dock button:disabled",
        "Components/Pages/Public/PractitionerPublicProfilePage.razor.css|.pub-who-sep",
        "Components/Pages/Platform/Legal/LegalDocumentsPage.razor.css|.lg-chev",
        "Components/Pages/Practitioner/VenuesPage.razor.css|.ven-card-photo--placeholder",
        "Components/Pages/Practitioner/VenuesPage.razor.css|.ven-photo-placeholder",
        "Components/Pages/Practitioner/ContentHub/PractitionerContentHubPage.razor.css|.ch-row-chev",
        "Components/Pages/Practitioner/InstructorsPage.razor.css|.ins-avatar",
        // Both carry aria-hidden="true" in SeoPreviewCard.razor — a breadcrumb chevron and the
        // placeholder glyph of an empty OG image, neither read out nor informational.
        "Components/Shared/SeoPreviewCard.razor.css|.seopv-sep",
        "Components/Shared/SeoPreviewCard.razor.css|.seopv-og-img--empty",
    ];

    private static readonly Regex TokenDeclaration =
        new(@"^\s*(--[a-z0-9-]+):\s*(#[0-9a-fA-F]{6})\s*;", RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex CssRule =
        new(@"(?<selector>[^{}]*)\{(?<body>[^{}]*)\}", RegexOptions.Compiled);

    private static readonly Regex TextColourDeclaration =
        new(@"(?:^|[;{\s])color:\s*var\((?<token>--[a-z0-9-]+)", RegexOptions.Compiled);

    [Fact]
    public void TextInkTokens_ClearAaOnEveryPaperSurface()
    {
        var failures = new List<string>();

        foreach (var (theme, tokens) in ReadThemeTokens())
        {
            foreach (var ink in TextInkTokens)
            {
                foreach (var paper in PaperSurfaces)
                {
                    var ratio = ContrastRatio(tokens[ink], tokens[paper]);
                    if (ratio < AaNormalText)
                        failures.Add($"{theme}: {ink} ({tokens[ink]}) on {paper} ({tokens[paper]}) = {ratio.ToString("F2", CultureInfo.InvariantCulture)}:1");
                }
            }
        }

        Assert.True(
            failures.Count == 0,
            $"An ink token used as body text is below WCAG AA {AaNormalText}:1 (#3571). Retune the token, or move it to NonTextInkTokens and migrate its call sites:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    /// <summary>
    /// The control for the fact above: a floor no token clears proves the ratio is actually computed,
    /// rather than the assertion passing because the parse returned nothing. Without it, deleting the
    /// token parser leaves <see cref="TextInkTokens_ClearAaOnEveryPaperSurface"/> green.
    /// </summary>
    [Fact]
    public void ContrastIsActuallyMeasured_NoTokenClearsAnImpossibleFloor()
    {
        var themes = ReadThemeTokens();
        Assert.Equal(2, themes.Count);

        foreach (var (theme, tokens) in themes)
        {
            Assert.Contains("--sumi-3", tokens.Keys);
            foreach (var ink in TextInkTokens)
                Assert.True(
                    ContrastRatio(tokens[ink], tokens["--paper"]) < 21.1,
                    $"{theme}: {ink} reported a contrast above the theoretical maximum — the parser or the formula is wrong.");
        }

        Assert.True(ContrastRatio("#ffffff", "#000000") > 20.9, "Contrast formula does not reproduce the known 21:1 maximum.");
        Assert.True(ContrastRatio("#5e7a3f", "#e8ddc8") < AaNormalText, "Contrast formula does not reproduce the measured 3.60:1 for --take on --paper (#3571).");
    }

    [Fact]
    public void NonTextInkTokens_AreNotUsedAsTextColour()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var offenders = new List<string>();

        foreach (var file in EnumerateAuthoredCss(webRoot))
        {
            var relative = Path.GetRelativePath(webRoot, file).Replace('\\', '/');

            foreach (Match rule in CssRule.Matches(File.ReadAllText(file)))
            {
                var selector = LastSelectorLine(rule.Groups["selector"].Value);

                foreach (Match declaration in TextColourDeclaration.Matches(rule.Groups["body"].Value))
                {
                    var token = declaration.Groups["token"].Value;
                    if (!NonTextInkTokens.Contains(token))
                        continue;

                    if (DecorativeOrDisabledAllowlist.Contains($"{relative}|{selector}"))
                        continue;

                    offenders.Add($"{relative}|{selector} → color: var({token})");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"A token that does not clear WCAG AA is used as a text colour (#3571). Use --sumi-3 for muted text and --take-ink for take-coloured text; add to the allowlist only if the glyph is decorative or the control is disabled:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    /// <summary>
    /// The control for the fact above: the scanner must be able to SEE a violation. A pattern that
    /// matches nothing, or a root that resolves to an empty tree, passes the guard for the wrong reason.
    /// </summary>
    [Fact]
    public void CallSiteScanner_FindsAPlantedViolation()
    {
        var planted = ".xx-planted {\n    color: var(--sumi-4);\n}\n";
        var found = CssRule.Matches(planted)
            .SelectMany(rule => TextColourDeclaration.Matches(rule.Groups["body"].Value).Select(m => m.Groups["token"].Value))
            .Where(NonTextInkTokens.Contains)
            .ToArray();

        Assert.Equal(["--sumi-4"], found);
        Assert.NotEmpty(EnumerateAuthoredCss(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web")));
    }

    private static IEnumerable<string> EnumerateAuthoredCss(string webRoot) =>
        Directory.EnumerateFiles(webRoot, "*.css", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static string LastSelectorLine(string selector)
    {
        var lines = selector.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            var line = lines[i].Trim();
            if (line.Length > 0 && !line.StartsWith("/*", StringComparison.Ordinal) && !line.StartsWith('*'))
                return line.TrimEnd(',');
        }

        return selector.Trim();
    }

    /// <summary>
    /// Reads the light and dark token blocks out of the theme file. The blocks are the two token
    /// SOURCES — a token redefined later inside the same block (e.g. --paper-3) wins, exactly as CSS
    /// would resolve it.
    /// </summary>
    private static Dictionary<string, Dictionary<string, string>> ReadThemeTokens()
    {
        var themeFile = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "radzen-theme.css");
        var css = File.ReadAllText(themeFile);

        return new Dictionary<string, Dictionary<string, string>>
        {
            ["light"] = ParseBlock(css, ":root,"),
            ["dark"] = ParseBlock(css, "[data-theme=\"dark\"] {"),
        };
    }

    private static Dictionary<string, string> ParseBlock(string css, string blockStart)
    {
        var start = css.IndexOf(blockStart, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Token block '{blockStart}' not found in radzen-theme.css — the guard cannot read the ladder it is asserting on.");

        var open = css.IndexOf('{', start);
        var end = css.IndexOf($"{Environment.NewLine}}}", open, StringComparison.Ordinal);
        if (end < 0)
            end = css.IndexOf("\n}", open, StringComparison.Ordinal);

        var block = css[open..(end < 0 ? css.Length : end)];

        var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in TokenDeclaration.Matches(block))
            tokens[match.Groups[1].Value] = match.Groups[2].Value;

        return tokens;
    }

    private static double ContrastRatio(string foreground, string background)
    {
        var a = RelativeLuminance(foreground);
        var b = RelativeLuminance(background);
        var (lighter, darker) = a > b ? (a, b) : (b, a);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(string hex)
    {
        var value = hex.TrimStart('#');
        var r = Channel(value[..2]);
        var g = Channel(value[2..4]);
        var b = Channel(value[4..6]);
        return (0.2126 * r) + (0.7152 * g) + (0.0722 * b);

        static double Channel(string pair)
        {
            var c = int.Parse(pair, NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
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
