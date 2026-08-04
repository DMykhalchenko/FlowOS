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

    /// <summary>An alias declaration — <c>--take-dark: var(--take-hi)</c> — which is themed iff its target is.</summary>
    private static readonly Regex TokenAlias =
        new(@"^\s*(--[a-z0-9-]+):\s*var\((--[a-z0-9-]+)\)\s*;", RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex LiteralColourDeclaration =
        new(@"(?:^|[;{\s])color:\s*(?<hex>#[0-9a-fA-F]{3,8})\s*(?:;|$)", RegexOptions.Compiled);

    private static readonly Regex ThemedFillDeclaration =
        new(@"(?:^|[;{\s])background(?:-color)?:\s*[^;]*var\((?<token>--[a-z0-9-]+)", RegexOptions.Compiled);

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

    /// <summary>
    /// #3575 — a hex LITERAL painted onto a themed fill. Both facts above read tokens, so a rule that
    /// writes <c>color: #fff</c> is invisible to them however dark the paper gets. The bell badge did
    /// exactly that: <c>background: var(--take); color: #fff</c>, and because <c>--take</c> is itself
    /// themed (#5e7a3f light, #88a55f dark) the pair was only ever checked in one of them — 4.85:1
    /// light, 2.77:1 DARK. A literal cannot be wrong in one theme; it is never checked in the other.
    ///
    /// The rule is a ban rather than a measurement on purpose: measuring would silently skip the pairs
    /// whose fill resolves through <c>var()</c> indirection, and a check that answers "cannot tell" as
    /// "fine" is the defect this file exists to stop. Use <c>--ink-on-take</c> on <c>--take-dark</c>
    /// (#3393); a literal over an UNTHEMED fill is untouched — the token is the same in both themes,
    /// so nothing is unverifiable about it.
    /// </summary>
    [Fact]
    public void HexLiteralInk_IsNotPaintedOntoAThemedFill()
    {
        var themes = ReadThemeTokens();
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var offenders = new List<string>();

        foreach (var file in EnumerateAuthoredCss(webRoot))
        {
            var relative = Path.GetRelativePath(webRoot, file).Replace('\\', '/');
            if (relative is "wwwroot/css/radzen-theme.css")
                continue;

            foreach (Match rule in CssRule.Matches(File.ReadAllText(file)))
            {
                var body = rule.Groups["body"].Value;
                var ink = LiteralColourDeclaration.Match(body);
                var fill = ThemedFillDeclaration.Match(body);
                if (!ink.Success || !fill.Success)
                    continue;

                var token = fill.Groups["token"].Value;
                if (!IsThemed(themes, token))
                    continue;

                offenders.Add($"{relative}|{LastSelectorLine(rule.Groups["selector"].Value)} → color: {ink.Groups["hex"].Value} on background: var({token})");
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"A hex literal is used as text on a THEMED fill, so its contrast is only ever checked in one theme (#3575). Use a token pair canon has measured — --ink-on-take on --take-dark (#3393):{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    /// <summary>
    /// The control for the fact above, in both directions: the scanner must FIND the shipped defect
    /// shape, and must NOT fire on a literal over an unthemed fill. Without the first half a broken
    /// pattern passes the guard silently; without the second the guard is a ban on all literals
    /// wearing a narrower description than it deserves.
    /// </summary>
    [Fact]
    public void LiteralInkScanner_FindsTheShippedShape_AndSparesAnUnthemedFill()
    {
        var themes = ReadThemeTokens();

        Assert.True(IsThemed(themes, "--take"), "--take must differ between themes — otherwise the guard's premise is wrong.");
        Assert.False(IsThemed(themes, "--ink-on-take"), "--ink-on-take is the same in both themes, so a literal over it is verifiable.");

        var shipped = ".flow-notification-badge {\n    background: var(--take);\n    color: #fff;\n}\n";
        var rule = CssRule.Match(shipped);
        Assert.Matches(LiteralColourDeclaration, rule.Groups["body"].Value);
        Assert.Equal("--take", ThemedFillDeclaration.Match(rule.Groups["body"].Value).Groups["token"].Value);

        var tokenised = ".flow-notification-badge {\n    background: var(--take-dark);\n    color: var(--ink-on-take);\n}\n";
        Assert.DoesNotMatch(LiteralColourDeclaration, CssRule.Match(tokenised).Groups["body"].Value);
    }

    /// <summary>
    /// A token is themed when the light and dark blocks give it different values. One level of
    /// <c>var()</c> indirection is resolved (<c>--take-dark: var(--take-hi)</c>); a token neither block
    /// defines is treated as UNTHEMED, since an unknown must not be spent as an accusation.
    /// </summary>
    private static bool IsThemed(Dictionary<string, Dictionary<string, string>> themes, string token)
    {
        var root = themes["light"];
        var light = Resolve(root, root, token);
        var dark = Resolve(themes["dark"], root, token);
        return light is not null && dark is not null && !string.Equals(light, dark, StringComparison.OrdinalIgnoreCase);

        // The dark block overrides a subset of :root, so a name it never redeclares still resolves —
        // through the root declaration, whose var() target the dark block may well override. That is
        // how --take-dark is themed while being declared once.
        static string? Resolve(Dictionary<string, string> theme, Dictionary<string, string> root, string name)
        {
            // Aliases are stored as "var(--target)"; follow at most three hops so a cycle cannot hang.
            for (var hop = 0; hop < 3; hop++)
            {
                if (!theme.TryGetValue(name, out var value) && !root.TryGetValue(name, out value))
                    return null;
                if (!value.StartsWith("var(", StringComparison.Ordinal))
                    return value;
                name = value[4..^1];
            }

            return null;
        }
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

        // #3575 — an alias carries its target's theming (--take-dark = var(--take-hi)), so a themedness
        // question about it cannot be answered from the hex declarations alone.
        foreach (Match match in TokenAlias.Matches(block))
            tokens[match.Groups[1].Value] = $"var({match.Groups[2].Value})";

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
