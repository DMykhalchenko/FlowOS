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
    private static readonly string[] LadderComponentStylesheets = ["Components/Shared/FlowCard.razor.css"];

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
            var file = Path.Combine(webRoot, stylesheet.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(file), $"A ladder component stylesheet named by the guard does not exist: {stylesheet}");

            foreach (Match rule in CssRule.Matches(File.ReadAllText(file)))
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

        foreach (var file in Directory.EnumerateFiles(webRoot, "*.razor", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                continue;

            var markup = File.ReadAllText(file);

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
