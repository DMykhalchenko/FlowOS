using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// The shell paints two things over the bottom of every authenticated page: the FlowDock pill and the
// paper-tone fade that rolls scrolled content off underneath it. A scroll body that reserves only the
// PILL therefore comes to rest inside the FADE — which is exactly what #3315 was: the fade reached
// 219px above a dock every body cleared with 96-120px, so the last control of every form sat under
// 55-80% page tone. #2404 had already raised the settings reserve to 180px for the same defect and
// fixed only the hit-testing half of it, because the number was chosen against the pill, not the fade.
//
// So the geometry has ONE source — --dock-h (the pill's own footprint), --dock-fade-ramp (the roll-off
// above it) and --dock-fade-h (their sum) — and this guard holds the two halves of the law together:
// a body that holds RESTING content reserves --dock-fade-h, and the feed, whose rows are meant to
// dissolve under the dock, deliberately does NOT. The second half is the control: without it the guard
// would be satisfied by reserving the ramp everywhere, which would quietly retire the roll-off.
public sealed class DockBottomReserveGuardTests
{
    private static readonly string WebRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private static string AppCss => File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, "..", "FlowOS.Web.UI", "wwwroot", "css", "app.css")));

    private static string ThemeCss => File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, "..", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css")));

    private static string DockCss =>
        File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, "Components", "Shared", "FlowDock.razor.css")));

    // A hand-rolled dock reserve: a bottom padding that adds the home-indicator inset to a pixel
    // literal large enough to be clearing the dock (≥60px — an ordinary page gutter is 12-32px),
    // without going through the shared tokens.
    private static readonly Regex HandRolledDockReserve =
        new(@"padding(-bottom)?\s*:[^;]*?\b(?:[6-9]\d|\d{3,})px[^;]*env\(safe-area-inset-bottom|"
            + @"padding(-bottom)?\s*:[^;]*env\(safe-area-inset-bottom[^;]*?\b(?:[6-9]\d|\d{3,})px",
            RegexOptions.Compiled);

    [Theory]
    [InlineData("--dock-h")]
    [InlineData("--dock-fade-ramp")]
    [InlineData("--dock-fade-h")]
    public void DockGeometryToken_IsDefinedExactlyOnce(string token)
    {
        var count = Regex.Matches(ThemeCss, Regex.Escape(token) + @"\s*:").Count;

        Assert.True(
            count == 1,
            $"{token} must be defined exactly once (found {count}) — the dock's geometry has one "
            + "source so a scroll body can reserve exactly what the shell paints over it (#3315).");
    }

    // D52-K4/K5: the boards (KeyStyleActual, KeyStyleCalendar, DockActions360) draw the label's bottom edge 22px above the screen bottom. `.dock-wrap` keeps that gap as its padding floor and --dock-h mirrors it, so
    // the two floors are one number — if they drift, every reserve sized against the token is wrong by the difference.
    [Fact]
    public void DockWrapFloor_EqualsTheFloorInDockHeightToken_AndIsTheBoardsTwentyTwo()
    {
        var wrap = Regex.Match(DockCss, @"\.dock-wrap\s*\{[^}]*?padding-bottom\s*:\s*max\([^;]*?,\s*(?<floor>\d+)px\)", RegexOptions.Singleline);
        var token = Regex.Match(ThemeCss, @"--dock-h\s*:\s*calc\(\s*\d+px\s*\+\s*max\([^;]*?,\s*(?<floor>\d+)px\)");

        Assert.True(wrap.Success && token.Success, "the floor of .dock-wrap's padding-bottom and of --dock-h could not be read.");
        Assert.Equal(wrap.Groups["floor"].Value, token.Groups["floor"].Value);
        Assert.Equal("22", token.Groups["floor"].Value);
    }

    [Fact]
    public void DockFade_TakesItsHeightFromTheToken_NotAPixelLiteral()
    {
        var rule = Regex.Match(DockCss, @"\.dock-fade\s*\{(?<body>[^}]*)\}").Groups["body"].Value;

        Assert.False(string.IsNullOrWhiteSpace(rule), ".dock-fade rule not found in FlowDock.razor.css.");
        Assert.True(
            rule.Contains("var(--dock-fade-h)"),
            ".dock-fade must take its height from var(--dock-fade-h) — the same token the scroll "
            + "bodies reserve. A literal height is how the fade and the reserves drifted apart (#3315).");
        Assert.True(
            rule.Contains("var(--dock-fade-ramp)"),
            ".dock-fade must become fully opaque at var(--dock-fade-ramp), i.e. by the top of the "
            + "pill — so the band that tints content is exactly the ramp a body reserves (#3315).");
    }

    // The bodies that hold content at REST. Each is a surface a user scrolls to its end and then reads
    // or taps — a form, a settings list, a detail sheet, a profile, the onboarding gate.
    [Theory]
    [InlineData("wwwroot/css/app.css", ".flow-content")]
    [InlineData("wwwroot/css/app.css", ".flow-create-body")]
    [InlineData("Components/Shared/ClientDetail.razor.css", ".cd-shell")]
    [InlineData("Components/Shared/FlowMasterDetail.razor.css", ".fmd-detail")]
    [InlineData("Components/Pages/Settings/SettingsPage.razor.css", ".stg-body")]
    [InlineData("Components/Shared/SettingsGroupList.razor.css", ".sgl")]
    public void RestingContentBody_ReservesTheFade_NotJustThePill(string relativePath, string selector)
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(relativePath.StartsWith("wwwroot/", StringComparison.Ordinal) ? Path.Combine(WebRoot, "..", "FlowOS.Web.UI") : WebRoot, relativePath.Replace('/', Path.DirectorySeparatorChar))));
        var reserves = Regex.Matches(css, Regex.Escape(selector) + @"[^{}]*\{(?<body>[^}]*)\}")
            .Select(m => m.Groups["body"].Value)
            .Any(body => body.Contains("var(--dock-fade-h)"));

        Assert.True(
            reserves,
            $"{selector} ({relativePath}) holds content at rest, so its bottom reserve must be "
            + "var(--dock-fade-h) — the dock's footprint PLUS the fade's ramp. Reserving the pill "
            + "alone leaves the last row under the fade's tone (#3315).");
    }

    // #3333 — the resting-body test above is satisfied by ANY .fmd-detail rule reserving the fade, and the
    // component has TWO scroll-owning .fmd-detail panes: the narrow bottom-sheet AND the wide master-detail
    // pane. The narrow one reserved the fade; the wide one reserved nothing, so a wide calendar EventDetail
    // came to rest 41px under the fade tone — and the .Any() check above stayed green the whole time. So
    // pin it from the other side: EVERY .fmd-detail rule that owns a scroll (overflow-y) must reserve the
    // fade, narrow sheet and wide pane alike. A pane that scrolls resting content under the dock is exactly
    // the surface the fade rolls off of.
    [Fact]
    public void EveryScrollOwningDetailPane_ReservesTheFade()
    {
        var masterDetailCss = File.ReadAllText(WebSources.Resolve(Path.Combine(
            WebRoot, "Components", "Shared", "FlowMasterDetail.razor.css")));

        var scrollPanes = Regex.Matches(masterDetailCss, @"(?<sel>[^{}]*fmd-detail[^{}]*)\{(?<body>[^}]*)\}")
            .Where(m => m.Groups["body"].Value.Contains("overflow-y"))
            // #9483 — the body of a pane that carries a foot (FlowPanelActions) is exempt: the keys' foot is the last row UNDER it and the dock is not drawn while the foot is (app.css), so there is no dock for its
            // last row to rest under. The foot is what the reserve was for; reserving the fade as well would leave a blank band above the keys.
            .Where(m => !m.Groups["sel"].Value.Contains("fmd-detail-body"))
            .ToList();

        Assert.True(scrollPanes.Count >= 2,
            "Expected both the narrow-sheet and the wide master-detail .fmd-detail panes to own a scroll "
            + $"(overflow-y); found {scrollPanes.Count}. Did the selectors change?");

        foreach (var pane in scrollPanes)
        {
            Assert.True(
                pane.Groups["body"].Value.Contains("var(--dock-fade-h)"),
                $"'{pane.Groups["sel"].Value.Trim()}' owns a scroll of resting content, so its bottom "
                + "reserve must be var(--dock-fade-h) — the dock's footprint PLUS the fade ramp. The wide "
                + "pane reserved nothing and the last row rested under the fade tone (#3333).");
        }
    }

    // #10160 (design chat, 11.11) — a sheet that HIDES the dock has no dock for its last field to clear, so its bottom is its own 24px plus the home-indicator inset, never the dock's fade reserve. The rule is
    // the shared panel's, for every HidesDock sheet: FlowSheet marks the panel, FlowSheetPanel.razor.css pads it. (Measured 495px on the discipline detail sheet and 531px on add-own before, against the 450px board.)
    [Fact]
    public void SheetThatHidesTheDock_DoesNotKeepTheFadeReserve()
    {
        var shared = Path.Combine(WebRoot, "Components", "Shared");
        var panelCss = File.ReadAllText(WebSources.Resolve(Path.Combine(shared, "FlowSheetPanel.razor.css")));
        var sheet = File.ReadAllText(WebSources.Resolve(Path.Combine(shared, "FlowSheet.razor")));

        Assert.Contains("HidesDock ? \"fsh-sheet--nodock\"", sheet);
        var rule = Regex.Match(panelCss, @"\.fsh-sheet--nodock\s*\{(?<body>[^}]*)\}").Groups["body"].Value;
        Assert.Contains("calc(24px + env(safe-area-inset-bottom))", rule);
        Assert.DoesNotContain("--dock-fade-h", rule);
    }

    // The board TeachDiscDetail draws the phone sheet 450px tall, more than its content: the detail sheet keeps that height on a phone (measured 450 at 390, 323 without it).
    [Fact]
    public void DisciplineDetailSheet_KeepsTheBoardsPhoneHeight()
    {
        Assert.Matches(@"@media \(max-width: 599px\)\s*\{\s*\.fsh-sheet\.tdb-sheet--detail\s*\{\s*min-height\s*:\s*450px\s*;", AppCss);
    }

    [Fact]
    public void Feed_ReservesThePillOnly_SoItsRowsStillDissolveUnderTheDock()
    {
        // #9462 — the feed is a list page now: its rows scroll in `.me-feed-scroll` (the list-page mechanism), no longer in the content area, so that is where the bottom reserve lives. Exactly ONE rule
        // of the feed's stylesheet sets it — two rules setting padding-bottom for the same surface is itself the ambiguity this guard exists to prevent — and `.flow-content:has(.me-feed)` must not
        // bring its own back (the content area has no padding-bottom of its own on a list page).
        var feedCss = File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, "Components", "Pages", "Student", "FeedPage.razor.css")));
        var reserveRules = Regex.Matches(feedCss, @"\.me-feed-scroll\s*\{(?<body>[^}]*)\}")
            .Select(m => m.Groups["body"].Value)
            .Where(body => body.Contains("padding-bottom"))
            .ToList();

        Assert.True(reserveRules.Count == 1,
            $"Expected exactly ONE .me-feed-scroll rule in FeedPage.razor.css to set padding-bottom; found "
            + $"{reserveRules.Count}. The feed's bottom reserve must have a single home, or which value wins "
            + "depends on source order.");
        Assert.DoesNotContain(
            Regex.Matches(AppCss, @"\.flow-content:has\(\.me-feed\)\s*\{(?<body>[^}]*)\}").Select(m => m.Groups["body"].Value),
            body => body.Contains("padding-bottom"));

        var rule = reserveRules[0];

        Assert.False(string.IsNullOrWhiteSpace(rule), ".me-feed-scroll rule not found in FeedPage.razor.css.");
        Assert.True(
            rule.Contains("var(--dock-h)") && !rule.Contains("var(--dock-fade-h)"),
            "The feed must reserve var(--dock-h) — the pill alone. Its rows are MEANT to dissolve "
            + "under the dock as they recede (component-canon §6); reserving the ramp there would "
            + "retire the roll-off the ramp exists for (#3315).");
    }

    // #11170 — the feed's lead-out under its last row is an END SPACER (`.fd::after`), not a padding on `.fd`. The split below the scroller is a flex item that shrinks to the scroller's height, so its rows overflow it and
    // a padding on that box sits under the box, not after the rows: measured at 390 on an iPhone, the scroll ended 57px under the dock. A flex item after the rows overflows with them. This holds the mechanism, not the
    // number: the pixel check is a live measurement (the PR of #11170).
    [Fact]
    public void FeedList_ReservesItsLeadOutAsAnEndSpacer_NotAPaddingOnTheShrinkingBox()
    {
        var feedCss = File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, "Components", "Pages", "Student", "FeedPage.razor.css")));

        var spacer = Regex.Match(feedCss, @"\.fd::after\s*\{(?<body>[^}]*)\}").Groups["body"].Value;
        Assert.False(string.IsNullOrWhiteSpace(spacer), ".fd::after (the feed's end spacer) was not found in FeedPage.razor.css.");
        Assert.Contains("var(--dock-h)", spacer);
        Assert.Matches(@"flex\s*:\s*0\s+0\s+auto", spacer);

        var list = Regex.Match(feedCss, @"(?<![\w-])\.fd\s*\{(?<body>[^}]*)\}").Groups["body"].Value;
        Assert.False(string.IsNullOrWhiteSpace(list), ".fd rule not found in FeedPage.razor.css.");
        Assert.DoesNotMatch(@"padding(-block|-bottom)?\s*:[^;]*--dock-h", list);
    }

    [Fact]
    public void NoCssHandRollsItsOwnDockReserve()
    {
        // The dock's own wrapper defines the footprint the token mirrors, and the auth pages carry the
        // AuthDock — a different surface with no fade behind it.
        var allowed = new[] { "FlowDock.razor.css", "AccountLayout.razor.css", "radzen-theme.css" };

        var offenders = WebSources
            .Enumerate(WebRoot, "*.css", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}telegram-miniapp{Path.DirectorySeparatorChar}")
                     && !allowed.Contains(Path.GetFileName(f)))
            .SelectMany(f => HandRolledDockReserve.Matches(File.ReadAllText(WebSources.Resolve(f)))
                .Where(m => !m.Value.Contains("--dock"))
                .Select(m => $"{Path.GetFileName(f)}: {m.Value.Trim()}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A bottom reserve sized in raw pixels + the home-indicator inset is a dock reserve that "
            + "does not know how far the fade reaches — use var(--dock-fade-h) (#3315). Offenders: "
            + string.Join(" | ", offenders));
    }

    // #3332 — the same law, from the other side. Every reserve above is sized against --dock-h, so the
    // pill's height must be a CONSTANT and not an emergent property of its labels. `.dk-key`/`.dk-act`
    // declared a fixed `width: 80px`, so «Скасувати заняття» wrapped inside the key: the contextual dock
    // measured 80.7px against the nav dock's 66.8px, the pill changed height the moment a feed item
    // opened, and --dock-h had been calibrated to the wrapped height — so the persistent nav dock
    // under-filled its own reserve by 14px. A key grows SIDEWAYS instead (min-width + a nowrap label),
    // which is what the canon mockups always drew. Without this guard the tokens above stay honest while
    // the thing they measure quietly changes size.
    [Fact]
    public void DockKeys_GrowSideways_SoThePillsHeightStaysConstant()
    {
        foreach (var selector in new[] { ".dk-key", ".dk-act" })
        {
            var block = DeclarationBlock(DockCss, selector);
            Assert.False(Regex.IsMatch(block, @"(?<!min-)width\s*:\s*\d"),
                $"'{selector}' must not declare a fixed width — a long label then wraps and the pill "
                + "grows taller than --dock-h (#3332). Use min-width.");
            Assert.Matches(@"min-width\s*:\s*\d", block);
        }

        var label = DeclarationBlock(DockCss, ".dk-inner span");
        Assert.Contains("white-space: nowrap", label, StringComparison.Ordinal);
    }

    // #4815 — the same #3332 law, on the auth dock's own keys (app.css, not FlowDock.razor.css: the
    // "EXACT nav-dock parity" comment above `.auth-dock` had drifted from #3332's fix). A fixed
    // `width: 80px` + `text-overflow: ellipsis` clipped "Open my studio" to "Open my…" at 390px; the
    // key must grow sideways instead, same as the nav dock.
    [Fact]
    public void AuthDockKeys_GrowSideways_InsteadOfEllipsising()
    {
        var block = DeclarationBlock(AppCss, ".auth-dock .adk");
        Assert.False(Regex.IsMatch(block, @"(?<!min-)width\s*:\s*\d"),
            "'.auth-dock .adk' must not declare a fixed width — a long label then clips instead of "
            + "growing the key (#4815). Use min-width.");
        Assert.Matches(@"min-width\s*:\s*\d", block);

        var label = DeclarationBlock(AppCss, ".auth-dock .adk span");
        Assert.Contains("white-space: nowrap", label, StringComparison.Ordinal);
        Assert.DoesNotContain("text-overflow", label, StringComparison.Ordinal);
    }

    // The first declaration block for an exact selector (the selector must start the line).
    private static string DeclarationBlock(string css, string selector)
    {
        var m = Regex.Match(css, @"^" + Regex.Escape(selector) + @"\s*\{([^}]*)\}",
            RegexOptions.Multiline);
        Assert.True(m.Success, $"no rule for '{selector}' in FlowDock.razor.css");
        return m.Groups[1].Value;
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
