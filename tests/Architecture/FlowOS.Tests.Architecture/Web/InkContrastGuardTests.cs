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
/// fails on values rather than on a screenshot nobody re-takes. The ladder can break in independent
/// ways, so there is one fact per way:
/// <list type="bullet">
///   <item>a text token's VALUE drifts below AA (<see cref="TextInkTokens_ClearAaOnEveryPaperSurface"/>);</item>
///   <item>a token that never clears AA is USED as a text colour (<see cref="NonTextInkTokens_AreNotUsedAsTextColour"/>);</item>
///   <item>a token is painted as foreground while belonging to NEITHER list, so no fact is about it
///     (<see cref="EveryForegroundToken_IsClassified"/> — #3590, the hole the two facts above had).</item>
/// </list>
///
/// The third one is the load-bearing addition, because the first two are only as complete as the lists
/// somebody remembered to write. <c>--ouchre</c> sat in neither for months at 2.82:1 while carrying
/// canon's validation messages, and the suite was green the whole time — not because the ink passed, but
/// because nothing asked. A guard whose coverage is a hand-written membership list reports on its own
/// memory, not on the code.
///
/// A row-level <c>opacity</c> composites every ink beneath it and can take an AA-clearing token under
/// 2:1 (on /platform/legal a superseded row measured 1.55:1, #3553). In the general case that is a
/// value no static reader can see, and the rule against it lives in docs/ui/design-tokens.md for a live
/// CDP pass to confirm. **One case is not general, though, and #3577 is it**: a depth ladder's floor is
/// a DERIVED constant (canon §6a-floor — the lowest alpha at which <c>--sumi</c> still clears AA), and
/// the components rendered inside a ladder are enumerable, so the composited value at the floor is
/// computable from the token file alone. <see cref="LadderInk_ClearsAaAtTheDerivedLadderFloor"/> does
/// that, and <see cref="LadderWrappers_RenderOnlyTheComponentsTheInkGuardKnows"/> keeps its list of
/// ladder components from going stale — which is the failure that let <c>fcal-depth</c> sit at .28 for
/// weeks after #3572 fixed the same defect in the feed.
/// </summary>
public sealed class InkContrastGuardTests
{
    private const double AaNormalText = 4.5;

    /// <summary>Every surface a page can put text on. A token must clear AA on the LIGHTEST of them.</summary>
    private static readonly string[] PaperSurfaces = ["--paper", "--paper-1", "--paper-2", "--paper-3"];

    /// <summary>Tokens canon permits as text at body sizes — see docs/ui/design-tokens.md § Ink ladder.</summary>
    private static readonly string[] TextInkTokens =
    [
        "--sumi", "--sumi-2", "--sumi-3", "--take-ink", "--ouchre-ink", "--rose-ink", "--key-rose",
        // #3595 — the element twins. Each holds its element's hue and moves only lightness/saturation,
        // so a discipline's label still reads as the same element as its aura (canon §2, owner ruling).
        "--wood-ink", "--fire-ink", "--earth-ink", "--metal-ink", "--water-ink",
        "--wave-ink", "--ai-ink",
    ];

    /// <summary>
    /// Tokens that do not clear AA in at least one theme and are therefore NOT text colours.
    /// <c>--take</c> and its lighter siblings are fills, borders and glows; the text-safe green is
    /// <c>--take-ink</c> (#3393). <c>--sumi-4</c> is hairlines, disabled fills and decorative glyphs.
    /// <c>--ouchre</c> and <c>--rose</c> joined them in #3590 — both are fill/line tones (between them 102
    /// background/border/shadow uses) whose foreground twins are <c>--ouchre-ink</c> / <c>--rose-ink</c>.
    /// The five discipline elements, <c>--wave</c> and <c>--ai</c> joined them in #3595 on the same
    /// argument: each is a PLANE, an aura and a hairline, and its label is the <c>-ink</c> twin.
    /// </summary>
    private static readonly string[] NonTextInkTokens =
    [
        "--sumi-4", "--take", "--take-hi", "--take-dark", "--take-glass", "--take-glass-hover", "--ouchre", "--rose",
        "--wood", "--fire", "--earth", "--metal", "--water", "--wave", "--ai",
    ];

    /// <summary>
    /// Painted as foreground on a NON-paper fill, so its contrast is a question about a PAIR that no static
    /// reader can answer — <c>--cta-ink</c> sits on <c>--cta-fill</c>, <c>--ink-on-take</c> on the dark theme's greens only
    /// (<see cref="InkOnTake_IsPaintedOnlyInTheDarkTheme"/>), <c>--paper</c> sits on a take or
    /// sumi plane. Measuring them against the paper family would report 1.00:1 and be confidently wrong.
    /// The pair is checked live instead, by <c>claims.js muted-ink-clears-aa-when-composited</c>, which
    /// reads the ACTUAL backdrop off the rendered page. <c>--key-fill-ink</c> is component-canon §3a's
    /// label on <c>--key-fill</c> (#6672), an alias of <c>--ink-on-take</c> declared in the theme file,
    /// which the local-alias reader does not follow. And <c>--sakura</c> (#7228): a calendar indicator's fill, reached
    /// through <c>--fcal-fill</c>, from which the title's ink is DERIVED (relative colour — dark on a light fill, light
    /// on a dark one); it is never painted as text itself, and the resulting pair is measured on the rendered cell
    /// by <c>probe-7228-calendar-text.js</c>. <c>--avatar-ink</c> (#9733) is the initials' ink on the five identity fills of a conversation's
    /// avatar (<c>--avatar-tone-0…4</c>, <c>--avatar-space</c>): the same in both themes, so not a paper pair. The four <c>--cover-*ink*</c> tokens (#7574) are the catalog card's
    /// text on its always-dark cover wash and on the cream sign square: not paper pairs in either theme, so the
    /// pair is read off the rendered card, not off the paper family.
    /// </summary>
    private static readonly string[] InkOnFillTokens =
    [
        "--ink-on-take", "--cta-ink", "--take-glass-ink", "--paper", "--sakura",
        "--cover-ink", "--cover-ink-2", "--cover-ink-3", "--cover-sign-ink", "--avatar-ink",
        "--accent-ink-light", "--accent-ink-dark",   // #7444 — the text of the space's accent key, on the accent fill; `TenantAccent` checks every pair on the server (AA 4.5 : 1)
        "--gift-card-ink",   // D52-X39 (#11551) — the words of the gift card, on its own dark green gradient in both themes
        // D52-C16a (#13234) — the class catalogue's inks sit on its own surfaces, not on the paper family; CatalogueInk_ClearsAaOnItsOwnSurfaces measures every pair.
        "--key-face",   // DEC-452 (#13678) — the closed eyes of the aria-hidden mark, on its own filled body
        "--cat-ink", "--cat-muted", "--cat-accent", "--cat-accent-ink", "--cat-soft-ink", "--cat-queue-ink", "--cat-low",
    ];

    /// <summary>
    /// Declared by something other than our palette, so their values are not ours to check: the
    /// <c>--tg-*</c> family is the Telegram Mini-App palette (<c>wwwroot/telegram-miniapp/app.css</c> holds
    /// fallbacks; the real values are injected by the Telegram client at runtime, per user theme).
    /// </summary>
    private static readonly string[] ExternallyThemedTokenPrefixes = ["--tg-"];

    /// <summary>
    /// Foreground tokens known to be UNDER AA, each with the issue tracking it. This exists so the guard's
    /// silence has to be BOUGHT WITH A NUMBER: an unfixed token is recorded here and stays visible in the
    /// suite's own source, instead of sitting in an allowlist that reads as approval. An entry without a
    /// tracking issue fails <see cref="EveryForegroundToken_IsClassified"/>.
    /// <para>
    /// EMPTY as of #3595, and that is the point of the mechanism rather than a reason to delete it: the
    /// seven entries it held (the five discipline elements, <c>--wave</c>, <c>--ai</c>) were all under AA
    /// as text, and every one of them is now a fill tone with an <c>-ink</c> twin above. The next token
    /// that reaches text unfixed lands here with its number, visible in the suite's own source.
    /// </para>
    /// </summary>
    private static readonly Dictionary<string, string> KnownUnderAaTokens = new(StringComparer.Ordinal);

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
        "Components/Shared/FlowLineField.razor.css|.lf-eye",
        "Components/Shared/PractitionerDetail.razor.css|.prd-row-go",
        "Components/Shared/HostLeaseDetail.razor.css|.hld-class-go",
        "Components/Shared/Settings/StoredPaymentMethodsBody.razor.css|.spm-row-action:disabled",
        "Components/Shared/Settings/PrivacySettingsBody.razor.css|.prv-row-action:disabled",
        "Components/Shared/Settings/PaymentsSettingsBody.razor.css|.ps-row-action:disabled",
        "Components/Shared/Settings/PublicCalendarFeedSettingsBody.razor.css|.pcf-arow-action:disabled",
        "Components/Shared/Settings/PublicCalendarFeedSettingsBody.razor.css|.pcf-row-action:disabled",
        "Components/Shared/Settings/NotificationsSettingsBody.razor.css|.ns-row-action:disabled",
        "Components/Shared/Settings/TelegramSettingsBody.razor.css|.tsb-row-action:disabled",
        "Components/Shared/Settings/TelegramSettingsBody.razor.css|.tsb-confirm-acts button:disabled",
        "Components/Pages/Public/ConversionFormPage.razor.css|.cf-dock button:disabled",
        "Components/Pages/Public/FeedbackPage.razor.css|.fb-dock button:disabled",
        "Components/Pages/Public/PractitionerPublicProfilePage.razor.css|.pub-who-sep",
        "Components/Pages/Platform/Legal/LegalDocumentsPage.razor.css|.lg-chev",
        "Components/Pages/Practitioner/VenuesPage.razor.css|.ven-card-photo--placeholder",
        "Components/Pages/Practitioner/VenuesPage.razor.css|.ven-photo-placeholder",
        "Components/Pages/Practitioner/ContentHub/PractitionerContentHubPage.razor.css|.ch-row-chev",
        // Both carry aria-hidden="true" in SeoPreviewCard.razor — a breadcrumb chevron and the
        // placeholder glyph of an empty OG image, neither read out nor informational.
        "Components/Shared/SeoPreviewCard.razor.css|.seopv-sep",
        "Components/Shared/SeoPreviewCard.razor.css|.seopv-og-img--empty",
        // aria-hidden="true" in PrivacyRequestsPage.razor — the "·" between the status pill and the
        // age line, punctuation between two elements that each carry their own readable text.
        "Components/Pages/Platform/Privacy/PrivacyRequestsPage.razor.css|.pq-sep",
        // aria-hidden="true" in SubscriptionsPage.razor — the same "·", between the status pill and the
        // period-end date, punctuation between two elements that each carry their own readable text.
        "Components/Pages/Platform/Billing/SubscriptionsPage.razor.css|.sb-sep",
        // aria-hidden="true" in FlowWaiterMark.razor — the brand mark itself; the words beside it say everything (DEC-452).
        "Components/Shared/FlowWaiterMark.razor.css|.fwk",
    ];

    /// <summary>
    /// Neutral ink — the tones that carry no meaning and so may be flattened to <c>--sumi</c> when a
    /// ladder leaves no tonal headroom (canon §6a-ink, #3577). Semantic ink is deliberately absent:
    /// <c>--take-ink</c> and <c>--ouchre</c> encode booked / attended / missed / full, which flattening
    /// would erase, so they are exempt here and their contrast inside a ladder is tracked as #3590.
    /// </summary>
    private static readonly string[] NeutralTextInks = ["--sumi", "--sumi-2", "--sumi-3"];

    /// <summary>
    /// The wrapper class each depth ladder puts around one row. A component rendered inside one of these
    /// is dimmed to the ladder floor and so is subject to §6a-ink.
    /// </summary>
    private static readonly string[] LadderWrapperClasses = ["fd-item", "fcal-panel-item", "fcal-week-item"];

    /// <summary>
    /// The scoped stylesheets of the components rendered inside a ladder wrapper. Today that is exactly
    /// one component — <see cref="LadderWrappers_RenderOnlyTheComponentsTheInkGuardKnows"/> asserts it,
    /// so this list cannot silently fall behind the markup.
    /// </summary>
    private static readonly string[] LadderComponentStylesheets = ["Components/Shared/FlowCard.razor.css", "Components/Shared/FlowSwipeRow.razor.css", "Components/Shared/FavoriteRow.razor.css", "Components/Shared/EnrollmentPlanRow.razor.css"];

    private static readonly Regex TokenDeclaration =
        new(@"^\s*(--[a-z0-9-]+):\s*(#[0-9a-fA-F]{6})\s*;", RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex CssRule =
        new(@"(?<selector>[^{}]*)\{(?<body>[^{}]*)\}", RegexOptions.Compiled);

    private static readonly Regex TextColourDeclaration =
        new(@"(?:^|[;{\s])color:\s*var\((?<token>--[a-z0-9-]+)", RegexOptions.Compiled);

    /// <summary>Any foreground paint — <c>color:</c> or <c>stroke:</c> — however the token is reached.</summary>
    private static readonly Regex ForegroundDeclaration =
        new(@"(?:^|[;{\s])(?:color|stroke)\s*:\s*[^;}]*?var\(\s*(?<token>--[a-z0-9-]+)", RegexOptions.Compiled);

    /// <summary>A local custom property that merely aliases another token: <c>--lp-rc-col: var(--fire)</c>.</summary>
    private static readonly Regex LocalAliasDeclaration =
        new(@"(--[a-z0-9-]+):\s*var\(\s*(--[a-z0-9-]+)\s*\)", RegexOptions.Compiled);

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

    [Theory]
    [InlineData("--cat-ink", "--cat-surface")]
    [InlineData("--cat-ink", "--cat-canvas")]
    [InlineData("--cat-muted", "--cat-surface")]
    [InlineData("--cat-muted", "--cat-canvas")]
    [InlineData("--cat-accent", "--cat-surface")]
    [InlineData("--cat-low", "--cat-surface")]
    [InlineData("--cat-soft-ink", "--cat-soft")]
    [InlineData("--cat-queue-ink", "--cat-queue")]
    [InlineData("--cat-accent-ink", "--cat-accent")]
    public void CatalogueInk_ClearsAaOnItsOwnSurfaces(string ink, string surface)
    {
        // The light values only (the first declaration in the file is the light one): a catalogue name may be an alias of a washi token (D52-K23), so follow it.
        var light = File.ReadAllText(WebSources.Resolve(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css")));
        string Value(string token)
        {
            var declared = Regex.Match(light, $@"{token}:\s*(?:var\((?<alias>--[a-z0-9-]+)\)|(?<hex>#[0-9a-fA-F]{{3,6}})|rgba\((?<r>\d+),\s*(?<g>\d+),\s*(?<b>\d+),\s*(?<a>[\d.]+)\))\s*;");
            if (declared.Groups["alias"].Success)
                return Value(declared.Groups["alias"].Value);
            if (declared.Groups["a"].Success)
                return Over(Value("--cat-surface"), declared);
            var hex = declared.Groups["hex"].Value;
            Assert.NotEmpty(hex);
            return hex.Length == 4 ? $"#{hex[1]}{hex[1]}{hex[2]}{hex[2]}{hex[3]}{hex[3]}" : hex;
        }

        Assert.True(ContrastRatio(Value(ink), Value(surface)) >= AaNormalText, $"{ink} on {surface} is under WCAG AA {AaNormalText}:1.");
    }

    // A translucent fill is what the eye sees: its colour laid over the card it sits on.
    private static string Over(string surface, Match rgba)
    {
        var alpha = double.Parse(rgba.Groups["a"].Value, CultureInfo.InvariantCulture);
        return "#" + string.Concat(new[] { "r", "g", "b" }.Select((channel, i) =>
        {
            var under = Convert.ToInt32(surface.Substring(1 + (i * 2), 2), 16);
            var over = int.Parse(rgba.Groups[channel].Value, CultureInfo.InvariantCulture);
            return ((int)Math.Round(under + ((over - under) * alpha))).ToString("x2", CultureInfo.InvariantCulture);
        }));
    }

    [Fact]
    public void NonTextInkTokens_AreNotUsedAsTextColour()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var offenders = new List<string>();

        foreach (var file in EnumerateAuthoredCss(webRoot))
        {
            var relative = WebSources.Relative(webRoot, file).Replace('\\', '/');

            foreach (Match rule in CssRule.Matches(File.ReadAllText(WebSources.Resolve(file))))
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
    /// "fine" is the defect this file exists to stop. Use <c>--cta-ink</c> on <c>--cta-fill</c>
    /// (#13729); a literal over an UNTHEMED fill is untouched — the token is the same in both themes,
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
            var relative = WebSources.Relative(webRoot, file).Replace('\\', '/');
            if (relative is "wwwroot/css/radzen-theme.css")
                continue;

            foreach (Match rule in CssRule.Matches(File.ReadAllText(WebSources.Resolve(file))))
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
    /// #3590 — a status ink is almost never painted on plain paper. It sits on a WASH OF ITS OWN TONE:
    /// <c>.auth-error</c> on an 8% red, <c>.ev-roster-badge--absent</c> and <c>.fc-cap-full</c> on
    /// <c>--ouchre-lo</c>, the status badges on a 10% rose. That wash moves the backdrop, so a token that
    /// clears AA against every paper can still fail where it is actually used.
    ///
    /// This fact exists because the live claim caught exactly that and this file did not: the first
    /// <c>--rose-ink</c> measured 4.53:1 on paper and <c>claims.js validation-message-ink-clears-aa</c>
    /// reported **4.01:1** on the real element. Rather than leave the pair to the live pass alone — which
    /// only covers the surfaces it happens to visit — the tint is derived here from the token file, so
    /// every <c>-ink</c>/<c>-lo</c> family is checked whether or not a claim visits it.
    /// </summary>
    [Fact]
    public void TextInkTokens_ClearAaOnTheirOwnTintedPlane()
    {
        var failures = new List<string>();
        var checkedPairs = 0;

        foreach (var (theme, tokens) in ReadThemeTokens())
        {
            foreach (var ink in TextInkTokens)
            {
                if (!ink.EndsWith("-ink", StringComparison.Ordinal))
                    continue;

                var family = ink[..^"-ink".Length];
                var tint = ReadTint($"{family}-lo", theme);
                if (tint is null)
                    continue;

                foreach (var paper in PaperSurfaces)
                {
                    var backdrop = Composite(tint.Value.Colour, tokens[paper], tint.Value.Alpha);
                    var ratio = CompositedContrastRatio(tokens[ink], backdrop, 1.0);
                    checkedPairs++;
                    if (ratio < AaNormalText)
                        failures.Add($"{theme}: {ink} ({tokens[ink]}) on {family}-lo over {paper} = {ratio.ToString("F2", CultureInfo.InvariantCulture)}:1");
                }
            }
        }

        // An -ink token whose family has no -lo tint contributes nothing, so a rename could silently empty
        // this fact. Both shipped families have one.
        Assert.True(checkedPairs >= 8, $"Only {checkedPairs} ink/tint pairs were measured — a family's -lo token was probably renamed, which would leave this fact passing over an empty set.");

        Assert.True(
            failures.Count == 0,
            $"A text ink is below WCAG AA on the tinted plane its own call sites paint it on (#3590) — clearing plain paper is not enough:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    /// <summary>
    /// The control for the fact above: the tint reader must actually resolve a wash, and the maths must
    /// reject a pair that is genuinely too close. A silent null from <see cref="ReadTint"/> would leave the
    /// fact green over nothing at all.
    /// </summary>
    [Fact]
    public void TintReader_ResolvesAWash_AndTheMathsRejectsABadPair()
    {
        var themes = ReadThemeTokens();

        var rose = ReadTint("--rose-lo", "light");
        var ouchre = ReadTint("--ouchre-lo", "light");
        Assert.NotNull(rose);
        Assert.NotNull(ouchre);
        Assert.InRange(rose!.Value.Alpha, 0.05, 0.25);
        Assert.InRange(ouchre!.Value.Alpha, 0.05, 0.25);

        // A wash makes the backdrop DIFFERENT from the paper — if it did not, this fact would be a duplicate
        // of TextInkTokens_ClearAaOnEveryPaperSurface.
        var paper = themes["light"]["--paper"];
        var washed = Composite(rose.Value.Colour, paper, rose.Value.Alpha);
        Assert.NotEqual(paper, washed, StringComparer.OrdinalIgnoreCase);

        // And the maths must be able to say no: --sumi-4 on that wash is nowhere near AA.
        Assert.True(CompositedContrastRatio(themes["light"]["--sumi-4"], washed, 1.0) < AaNormalText,
            "--sumi-4 must fail on a tinted plane — if it passes, the compositing or the ratio is wrong.");
        Assert.Null(ReadTint("--no-such-lo", "light"));
    }

    /// <summary>
    /// A tint token as a colour + alpha. Handles both shipped forms: a literal
    /// <c>rgba(184,115,51,.13)</c> and the <c>color-mix(in srgb, var(--rose) 13%, transparent)</c> that
    /// <c>--rose-lo</c> uses. Returns null when the token is absent or in a form this cannot read —
    /// an unreadable tint is skipped, never guessed.
    /// </summary>
    private static (string Colour, double Alpha)? ReadTint(string token, string theme)
    {
        var themes = ReadThemeTokens();
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css")));
        var blockStart = theme == "light" ? ":root," : "[data-theme=\"dark\"] {";
        var start = css.IndexOf(blockStart, StringComparison.Ordinal);
        var open = css.IndexOf('{', start);
        var end = css.IndexOf("\n}", open, StringComparison.Ordinal);
        var block = css[open..(end < 0 ? css.Length : end)];

        var declaration = Regex.Match(block, $@"{Regex.Escape(token)}:\s*([^;]+);");
        // The dark block does not redeclare every tint; fall back to :root exactly as CSS would.
        if (!declaration.Success && theme != "light")
            return ReadTint(token, "light");
        if (!declaration.Success)
            return null;

        var value = declaration.Groups[1].Value.Trim();

        var rgba = Regex.Match(value, @"rgba?\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*,\s*([\d.]+)\s*\)");
        if (rgba.Success)
            return ($"#{int.Parse(rgba.Groups[1].Value):x2}{int.Parse(rgba.Groups[2].Value):x2}{int.Parse(rgba.Groups[3].Value):x2}",
                    double.Parse(rgba.Groups[4].Value, CultureInfo.InvariantCulture));

        var mix = Regex.Match(value, @"color-mix\(in srgb,\s*var\((--[a-z0-9-]+)\)\s*([\d.]+)%,\s*transparent\s*\)");
        if (mix.Success && themes[theme].TryGetValue(mix.Groups[1].Value, out var baseColour))
            return (baseColour, double.Parse(mix.Groups[2].Value, CultureInfo.InvariantCulture) / 100.0);

        return null;
    }

    /// <summary>Flattens a translucent colour over an opaque one, returning the resulting hex.</summary>
    private static string Composite(string foreground, string background, double alpha)
    {
        var (fr, fg, fb) = Rgb(foreground);
        var (br, bg, bb) = Rgb(background);
        return $"#{(int)Math.Round((fr * alpha) + (br * (1 - alpha))):x2}"
             + $"{(int)Math.Round((fg * alpha) + (bg * (1 - alpha))):x2}"
             + $"{(int)Math.Round((fb * alpha) + (bb * (1 - alpha))):x2}";
    }

    /// <summary>
    /// #3590 — THE HOLE THIS FILE HAD. The two facts above check the tokens someone thought to list, so a
    /// token in NEITHER list was never the subject of any assertion. <c>--ouchre</c> was exactly that: 2.82:1
    /// on <c>--paper</c>, under AA for text and under even the 3:1 bar for a glyph, canon-mandated for
    /// validation messages (§2) and the danger dock key (§4a), used as foreground in 25 places — and the
    /// suite was green, not because the ink passed but because nothing asked. <c>--rose</c> was the same,
    /// worse in DARK (3.23:1), carrying every field-validation message.
    ///
    /// So this fact inverts the direction: instead of measuring a list, it reads every token the CSS
    /// actually paints as FOREGROUND and requires each to be CLASSIFIED. A new token cannot arrive
    /// unexamined; the suite stops and asks which bucket it belongs to.
    ///
    /// Deliberately NOT "measure every foreground token against every paper" — that was tried while writing
    /// this and reported 14 offenders out of 16, most of them false: <c>--ink-on-take</c> at 1.00:1 on paper
    /// it never touches, <c>--sumi-4</c> on decorative glyphs the allowlist already covers. An over-blocking
    /// guard gets switched off, which is worse than the narrow one it replaced. Classification is the honest
    /// middle: it cannot say a pair is fine, but it can refuse to let a token through unnamed.
    ///
    /// LOCAL ALIASES ARE RESOLVED, because they are a bypass. <c>Home.razor.css</c> declares
    /// <c>--lp-rc-col: var(--fire)</c> and paints text with the alias, so a scan that only looked at the
    /// name in the <c>color:</c> declaration would classify <c>--lp-rc-col</c> (unknown, undeclared in the
    /// palette) and never see <c>--fire</c> (tracked, under AA in light). Any token not declared in the
    /// theme file is followed through the authored CSS until it reaches a palette token.
    /// </summary>
    [Fact]
    public void EveryForegroundToken_IsClassified()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var aliases = ReadLocalAliases(webRoot);
        var themeTokens = ReadThemeTokens()["light"];
        var unclassified = new List<string>();
        var untracked = new List<string>();
        var seen = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var (token, site) in EnumerateForegroundTokens(webRoot))
        {
            foreach (var resolved in ResolveToPaletteTokens(token, aliases, themeTokens))
            {
                seen.Add(resolved);

                if (ExternallyThemedTokenPrefixes.Any(p => resolved.StartsWith(p, StringComparison.Ordinal)))
                    continue;
                if (TextInkTokens.Contains(resolved) || NonTextInkTokens.Contains(resolved) || InkOnFillTokens.Contains(resolved))
                    continue;
                if (KnownUnderAaTokens.TryGetValue(resolved, out var issue))
                {
                    if (string.IsNullOrWhiteSpace(issue))
                        untracked.Add($"{resolved} (first seen at {site})");
                    continue;
                }

                unclassified.Add($"{resolved} at {site}" + (resolved == token ? "" : $" (via the local alias {token})"));
            }
        }

        // A scan that found nothing would pass every assertion below. The palette has been well over a dozen
        // foreground tokens for as long as this file has existed; a sudden collapse means the scanner broke.
        Assert.True(seen.Count >= 10, $"Only {seen.Count} foreground tokens were found across src/Web — the scanner is measuring almost nothing, which would pass this guard for the wrong reason. Seen: {string.Join(", ", seen)}");

        Assert.True(
            untracked.Count == 0,
            $"A token in {nameof(KnownUnderAaTokens)} carries no tracking issue — the guard's silence has to be bought with a number (#3590):{Environment.NewLine}{string.Join(Environment.NewLine, untracked)}");

        Assert.True(
            unclassified.Count == 0,
            $"A token is painted as FOREGROUND but is classified nowhere, so no fact in this suite is about it — the exact hole that let --ouchre ship at 2.82:1 (#3590). Put it in one:{Environment.NewLine}"
            + $"  · {nameof(TextInkTokens)} — body text on a paper surface; it must then clear AA on every paper.{Environment.NewLine}"
            + $"  · {nameof(NonTextInkTokens)} — a fill/line tone that must not be foreground; add the call site to {nameof(DecorativeOrDisabledAllowlist)} only if the glyph is decorative or the control disabled.{Environment.NewLine}"
            + $"  · {nameof(InkOnFillTokens)} — painted on a non-paper fill, so the pair is verified live by claims.js instead.{Environment.NewLine}"
            + $"  · {nameof(KnownUnderAaTokens)} — under AA and not fixed yet; the entry must name the issue tracking it.{Environment.NewLine}"
            + $"{string.Join(Environment.NewLine, unclassified.Distinct())}");
    }

    /// <summary>
    /// The control for the fact above, in both directions. It must FIND a token nobody classified — else a
    /// broken scanner leaves the guard green — and it must RESOLVE a local alias to its palette token, which
    /// is the bypass the fact exists to close.
    /// </summary>
    [Fact]
    public void ClassificationScanner_FindsAnUnclassifiedToken_AndResolvesAnAlias()
    {
        var found = ForegroundDeclaration.Matches(".x-planted {\n    color: var(--totally-unclassified);\n}\n")
            .Select(m => m.Groups["token"].Value)
            .ToArray();
        Assert.Equal(["--totally-unclassified"], found);

        // The looser composite form must be seen too — a token reached through color-mix() paints text
        // exactly as much as a bare var() does.
        var composite = ForegroundDeclaration.Matches(".y { color: color-mix(in srgb, var(--sneaky) 80%, transparent); }")
            .Select(m => m.Groups["token"].Value)
            .ToArray();
        Assert.Equal(["--sneaky"], composite);

        // And the alias hop: --lp-rc-col is declared as var(--fire) in Home.razor.css, so a foreground use of
        // the alias must classify as --fire.
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var aliases = ReadLocalAliases(webRoot);
        var themeTokens = ReadThemeTokens()["light"];
        Assert.True(aliases.ContainsKey("--lp-rc-col"), "The alias fixture this control depends on is gone from Home.razor.css — re-point the control at a live alias rather than deleting it.");
        var viaAlias = ResolveToPaletteTokens("--lp-rc-col", aliases, themeTokens);

        // BOTH, not either: the alias is redeclared per modifier, and an earlier draft of this resolver kept
        // only the first mapping — classifying the innocent --sumi-3 and never seeing --fire reach text. This
        // control is what caught that, so it asserts the whole set rather than one member.
        Assert.Contains("--fire", viaAlias);
        Assert.Contains("--sumi-3", viaAlias);

        // A palette token resolves to itself, and an unknown name is returned unchanged rather than thrown
        // away — an unknown must reach the verdict as "classify this", never vanish.
        Assert.Equal(["--sumi"], ResolveToPaletteTokens("--sumi", aliases, themeTokens));
        Assert.Equal(["--nope"], ResolveToPaletteTokens("--nope", aliases, themeTokens));
    }

    /// <summary>
    /// Every <c>color:</c> / <c>stroke:</c> declaration in authored CSS, with the token it paints. Looser
    /// than <see cref="TextColourDeclaration"/> on purpose: it also catches a token reached through
    /// <c>color-mix()</c> or behind a fallback (<c>var(--x, #fff)</c>), because under-scanning here means a
    /// token slips past classification, which is the whole defect.
    /// </summary>
    private static IEnumerable<(string Token, string Site)> EnumerateForegroundTokens(string webRoot)
    {
        foreach (var file in EnumerateAuthoredCss(webRoot))
        {
            var relative = WebSources.Relative(webRoot, file).Replace('\\', '/');
            foreach (Match rule in CssRule.Matches(File.ReadAllText(WebSources.Resolve(file))))
            {
                var selector = LastSelectorLine(rule.Groups["selector"].Value);
                foreach (Match declaration in ForegroundDeclaration.Matches(rule.Groups["body"].Value))
                    yield return (declaration.Groups["token"].Value, $"{relative}|{selector}");
            }
        }
    }

    /// <summary>
    /// Custom properties declared in authored CSS outside the theme file, mapped to EVERY token they alias.
    /// Only <c>--x: var(--y)</c> forms matter here — a local property holding a literal is its own value and
    /// cannot smuggle a palette token to a text run.
    ///
    /// A SET, not one value, and the control for this fact is what proved it necessary: <c>Home.razor.css</c>
    /// declares <c>--lp-rc-col</c> five times — <c>var(--sumi-3)</c> on the base rule and <c>var(--fire)</c>,
    /// <c>var(--water)</c>… on the modifiers. Keeping the first mapping classified the alias as the innocent
    /// <c>--sumi-3</c> and never saw <c>--fire</c> reach text, which is precisely the bypass this resolver
    /// exists to close. One alias, many inks, all of them checked.
    /// </summary>
    private static Dictionary<string, HashSet<string>> ReadLocalAliases(string webRoot)
    {
        var aliases = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var file in EnumerateAuthoredCss(webRoot))
        {
            if (Path.GetFileName(file) == "radzen-theme.css")
                continue;
            foreach (Match match in LocalAliasDeclaration.Matches(File.ReadAllText(WebSources.Resolve(file))))
            {
                if (!aliases.TryGetValue(match.Groups[1].Value, out var targets))
                    aliases[match.Groups[1].Value] = targets = new HashSet<string>(StringComparer.Ordinal);
                targets.Add(match.Groups[2].Value);
            }
        }

        return aliases;
    }

    /// <summary>
    /// Every palette token a foreground name can reach. A name that is not an alias resolves to itself —
    /// including an unknown one, which must arrive at the verdict as "classify this" rather than vanish.
    /// </summary>
    private static IReadOnlyCollection<string> ResolveToPaletteTokens(string token, Dictionary<string, HashSet<string>> aliases, Dictionary<string, string> themeTokens)
    {
        var resolved = new SortedSet<string>(StringComparer.Ordinal);
        var pending = new Queue<(string Token, int Hop)>();
        pending.Enqueue((token, 0));
        var visited = new HashSet<string>(StringComparer.Ordinal) { token };

        while (pending.Count > 0)
        {
            var (current, hop) = pending.Dequeue();
            if (themeTokens.ContainsKey(current) || hop >= 4 || !aliases.TryGetValue(current, out var targets))
            {
                resolved.Add(current);
                continue;
            }

            foreach (var target in targets)
                if (visited.Add(target))
                    pending.Enqueue((target, hop + 1));
        }

        return resolved;
    }

    /// <summary>
    /// #3577 — inside a depth ladder a neutral ink must clear AA at the ladder's FLOOR, not merely at
    /// full opacity. The row's opacity composites its text, so <c>--sumi-3</c> — innocent on its own
    /// after #3571 — reads 2.57:1 in light once its row recedes. #3572 raised the floor and thereby
    /// fixed the row's PRIMARY ink; arithmetic says it could never fix the secondary line, because
    /// <c>--sumi-2</c> would need alpha .87 and <c>--sumi-3</c> .997, and <c>--sumi</c> is the top of the
    /// ink ladder with nothing darker to promote to. So the ruling was: one ink for every neutral run,
    /// hierarchy by size and weight (canon §6a-ink).
    ///
    /// The floor is DERIVED from the live tokens, never pinned. A literal .68 here would rebuild the
    /// exact defect this file exists to catch, one layer up: if an ink moves so the true floor becomes
    /// .80, a pinned .68 would keep calling a genuinely failing row legal. claims.js
    /// (muted-ink-clears-aa-when-composited) derives the same number off the rendered page, so the
    /// static and live readings cannot drift apart.
    /// </summary>
    [Fact]
    public void LadderInk_ClearsAaAtTheDerivedLadderFloor()
    {
        var themes = ReadThemeTokens();
        var floor = DerivedLadderFloor(themes);
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var offenders = new List<string>();

        foreach (var stylesheet in LadderComponentStylesheets)
        {
            var file = WebSources.Resolve(Path.Combine(webRoot, stylesheet.Replace('/', Path.DirectorySeparatorChar)));
            Assert.True(File.Exists(file), $"A ladder component stylesheet named by the guard does not exist: {stylesheet}");

            foreach (Match rule in CssRule.Matches(File.ReadAllText(WebSources.Resolve(file))))
            {
                var selector = LastSelectorLine(rule.Groups["selector"].Value);

                foreach (Match declaration in TextColourDeclaration.Matches(rule.Groups["body"].Value))
                {
                    var token = declaration.Groups["token"].Value;
                    if (!NeutralTextInks.Contains(token))
                        continue;

                    foreach (var (theme, tokens) in themes)
                    {
                        var ratio = CompositedContrastRatio(tokens[token], tokens["--paper"], floor);
                        if (ratio < AaNormalText)
                            offenders.Add(
                                $"{stylesheet}|{selector} → color: var({token}) = {ratio.ToString("F2", CultureInfo.InvariantCulture)}:1 in {theme} " +
                                $"at the ladder floor {floor.ToString("F3", CultureInfo.InvariantCulture)}");
                    }
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"A neutral ink inside a depth ladder is below WCAG AA {AaNormalText}:1 once the row recedes (#3577, canon §6a-ink). " +
            $"Use --sumi — it is the only neutral that survives the floor — and carry hierarchy with size and weight. " +
            $"Lowering the floor is explicitly not the way out:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    /// <summary>
    /// The staleness guard for the fact above, and the point of the whole pair. A hand-listed set of
    /// ladder components is only as good as its last update, and this project has already paid for that
    /// once: #3572 fixed the feed's floor while <c>fcal-depth</c> kept its .28 for weeks, because the
    /// rule named the surfaces someone had measured rather than the shape it was about (#3576). So the
    /// markup is asked instead — every component rendered inside a ladder wrapper must be one the ink
    /// guard knows about. Drop a new component into a feed row and this fails, naming it.
    /// </summary>
    [Fact]
    public void LadderWrappers_RenderOnlyTheComponentsTheInkGuardKnows()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var known = LadderComponentStylesheets
            .Select(path => Path.GetFileName(path)[..^".razor.css".Length])
            .ToHashSet(StringComparer.Ordinal);

        var found = new SortedSet<string>(StringComparer.Ordinal);
        var wrappersSeen = 0;

        foreach (var file in WebSources.Enumerate(webRoot, "*.razor", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                continue;

            var markup = File.ReadAllText(WebSources.Resolve(file));

            foreach (var wrapper in LadderWrapperClasses)
            {
                foreach (var component in ComponentsInsideWrapper(markup, wrapper, ref wrappersSeen))
                    found.Add(component);
            }
        }

        Assert.True(wrappersSeen > 0, "No ladder wrapper was found in any .razor — the scanner is measuring nothing, which would pass this guard for the wrong reason.");

        var unknown = found.Where(component => !known.Contains(component)).ToArray();

        Assert.True(
            unknown.Length == 0,
            $"A component is rendered inside a depth ladder but is not covered by the §6a-ink guard (#3577). " +
            $"Add its scoped stylesheet to {nameof(LadderComponentStylesheets)} and make its neutral ink --sumi, " +
            $"or explain in canon §6a-ink why the ladder does not dim it:{Environment.NewLine}{string.Join(Environment.NewLine, unknown)}");
    }

    /// <summary>
    /// The control for the pair above, in both directions — an instrument is not evidence until it has
    /// shown it can answer "no". The floor measurement must REJECT the inks the ruling retired and
    /// ACCEPT the one it kept; and the wrapper scanner must find a planted component. Without the first
    /// half, a compositing bug that returns the unfaded ratio leaves the guard green while every ink
    /// passes for the wrong reason.
    /// </summary>
    [Fact]
    public void LadderFloorMeasurement_CanAnswerNo()
    {
        var themes = ReadThemeTokens();
        var floor = DerivedLadderFloor(themes);

        Assert.InRange(floor, 0.60, 0.75);

        var light = themes["light"];
        Assert.True(
            CompositedContrastRatio(light["--sumi"], light["--paper"], floor) >= AaNormalText,
            "--sumi must clear AA at the floor derived FROM --sumi — otherwise the derivation is wrong.");
        Assert.True(
            CompositedContrastRatio(light["--sumi-3"], light["--paper"], floor) < AaNormalText,
            "--sumi-3 must FAIL at the ladder floor in light (measured 2.57:1) — if it passes, compositing is not being applied.");
        Assert.True(
            CompositedContrastRatio(light["--sumi-2"], light["--paper"], floor) < AaNormalText,
            "--sumi-2 must FAIL at the ladder floor in light (measured 3.04:1) — this is the #3342 rung that was one step short.");

        // Unfaded, both clear AA — so the failures above are the ladder's doing, not a token defect.
        Assert.True(ContrastRatio(light["--sumi-3"], light["--paper"]) >= AaNormalText, "--sumi-3 must clear AA unfaded (#3571 retuned it) — else this is #3571's defect, not #3577's.");
        Assert.True(ContrastRatio(light["--sumi-2"], light["--paper"]) >= AaNormalText, "--sumi-2 must clear AA unfaded.");

        var planted = "<div class=\"fd-item\">\n  <FlowPlanted Item=\"@x\" />\n</div>\n";
        var seen = 0;
        Assert.Equal(["FlowPlanted"], ComponentsInsideWrapper(planted, "fd-item", ref seen).ToArray());
        Assert.Equal(1, seen);

        // A component OUTSIDE the wrapper must not be attributed to it, or the guard is a ban on
        // everything in the file wearing a narrower description than it deserves.
        var outside = "<div class=\"fd-item\">\n  <FlowCard />\n</div>\n<FlowElsewhere />\n";
        var seenAgain = 0;
        Assert.Equal(["FlowCard"], ComponentsInsideWrapper(outside, "fd-item", ref seenAgain).ToArray());
    }

    /// <summary>
    /// The ladder floor, derived exactly as canon §6a-floor defines it: the lowest alpha at which
    /// <c>--sumi</c> composited on <c>--paper</c> still clears AA, taken as the WORST of the two themes
    /// — one floor is authored for both, so the binding theme is whichever needs more alpha (light).
    /// </summary>
    private static double DerivedLadderFloor(Dictionary<string, Dictionary<string, string>> themes)
    {
        var floor = 0.0;

        foreach (var (_, tokens) in themes)
        {
            for (var step = 1; step <= 1000; step++)
            {
                var alpha = step / 1000.0;
                if (CompositedContrastRatio(tokens["--sumi"], tokens["--paper"], alpha) < AaNormalText)
                    continue;

                floor = Math.Max(floor, alpha);
                break;
            }
        }

        Assert.True(floor > 0, "No alpha lets --sumi clear AA on --paper — the derivation or the tokens are wrong.");
        return floor;
    }

    /// <summary>
    /// Components rendered inside a <paramref name="wrapper"/>-classed element. Walks the div nesting
    /// from the wrapper's own tag so a component further down the file is not attributed to it.
    /// </summary>
    private static List<string> ComponentsInsideWrapper(string markup, string wrapper, ref int wrappersSeen)
    {
        var components = new List<string>();
        var needle = $"class=\"{wrapper}";

        for (var at = markup.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = markup.IndexOf(needle, at + 1, StringComparison.Ordinal))
        {
            // Guard against .fd-item matching a longer class name (.fd-item-inner would be a different thing).
            var after = at + needle.Length;
            if (after < markup.Length && markup[after] is not ('"' or ' '))
                continue;

            var tagEnd = markup.IndexOf('>', after);
            if (tagEnd < 0)
                continue;

            wrappersSeen++;
            var depth = 1;

            for (var i = tagEnd + 1; i < markup.Length && depth > 0; i++)
            {
                if (markup[i] != '<')
                    continue;

                if (markup.AsSpan(i).StartsWith("</div"))
                {
                    depth--;
                    continue;
                }

                var close = markup.IndexOf('>', i);
                if (close < 0)
                    break;

                var tag = markup[i..close];
                var selfClosing = tag.TrimEnd().EndsWith('/');

                if (tag.StartsWith("<div", StringComparison.Ordinal))
                {
                    if (!selfClosing)
                        depth++;
                    continue;
                }

                // A Blazor component tag is PascalCase; plain HTML is lower-case.
                var name = new string(tag[1..].TakeWhile(char.IsLetterOrDigit).ToArray());
                if (name.Length > 0 && char.IsUpper(name[0]))
                    components.Add(name);
            }
        }

        return components;
    }

    private static double CompositedContrastRatio(string foreground, string background, double alpha)
    {
        var (fr, fg, fb) = Rgb(foreground);
        var (br, bg, bb) = Rgb(background);

        var over = Luminance(
            (fr * alpha) + (br * (1 - alpha)),
            (fg * alpha) + (bg * (1 - alpha)),
            (fb * alpha) + (bb * (1 - alpha)));
        var under = Luminance(br, bg, bb);

        var (lighter, darker) = over > under ? (over, under) : (under, over);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static (double R, double G, double B) Rgb(string hex)
    {
        var value = hex.TrimStart('#');
        return (
            int.Parse(value[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(value[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(value[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    private static double Luminance(double r, double g, double b) =>
        (0.2126 * Channel(r)) + (0.7152 * Channel(g)) + (0.0722 * Channel(b));

    private static double Channel(double value)
    {
        var c = value / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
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

    /// <summary>
    /// #13729 — <c>--ink-on-take</c> is a dark ink in BOTH themes, while <c>--take</c>, <c>--take-hi</c> and <c>--take-dark</c> are
    /// dark greens in the light one: the pair reads 3.7 : 1 and worse there, and passes every check that looks at one theme only.
    /// A filled key, mark or badge takes <c>--cta-fill</c> with <c>--cta-ink</c>; the dark ink is left to rules of the dark theme.
    /// </summary>
    [Fact]
    public void InkOnTake_IsPaintedOnlyInTheDarkTheme()
    {
        Assert.Equal([".xx-key"], DarkInkOutsideTheDarkTheme("/* [data-theme=\"dark\"] */\n.xx-key { background: var(--take); color: var(--ink-on-take); }\n[data-theme=\"dark\"] .xx-ok { color: var(--ink-on-take); }\n"));

        var offenders = new[] { "FlowOS.Web", "FlowOS.Web.UI" }
            .Select(project => Path.Combine(FindRepoRoot(), "src", "Web", project))
            .SelectMany(root => EnumerateAuthoredCss(root).SelectMany(file =>
                DarkInkOutsideTheDarkTheme(File.ReadAllText(WebSources.Resolve(file)))
                    .Select(selector => $"{WebSources.Relative(root, file)}|{selector}")))
            .ToList();

        Assert.True(offenders.Count == 0, $"--ink-on-take outside the dark theme (#13729). Use --cta-ink on --cta-fill:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    private static IEnumerable<string> DarkInkOutsideTheDarkTheme(string css) =>
        CssRule.Matches(Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline))
            .Where(rule => ForegroundDeclaration.Matches(rule.Groups["body"].Value).Any(m => m.Groups["token"].Value == "--ink-on-take")
                        && !rule.Groups["selector"].Value.Contains("[data-theme=\"dark\"]", StringComparison.Ordinal))
            .Select(rule => LastSelectorLine(rule.Groups["selector"].Value));

    private static IEnumerable<string> EnumerateAuthoredCss(string webRoot) =>
        WebSources.Enumerate(webRoot, "*.css", SearchOption.AllDirectories)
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
        var themeFile = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css");
        var css = File.ReadAllText(WebSources.Resolve(themeFile));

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
