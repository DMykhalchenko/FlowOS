// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #9340 — one bottom element under <c>MainLayout</c> (DEC-189 C3, DEC-202). A page that pins its OWN bar to the bottom of the screen
/// (<c>position: fixed</c> + <c>bottom</c>) sits beside or over the navigation dock — the «second dock» the owner reported on 2026-11-02.
/// The dock carries every action of a surface (<c>ShellDockState</c>) or, from 768 px, the bar at the foot of its panel (<c>FlowPanelActions</c>);
/// a surface does not draw a third place.
///
/// So: a selector that is fixed AND has a <c>bottom</c> offset, anywhere in the web project's CSS, must be on <see cref="Allowed"/> with its reason.
/// Fixed and bottom are paired PER FILE AND PER SELECTOR, not per rule — <c>.ff-fab</c> says <c>position: fixed</c> in one rule and <c>bottom</c> in the next,
/// and a rule-by-rule read misses exactly that shape. The allowlist can only shrink: an entry whose selector no longer matches fails the build so the
/// list names what exists. Entries whose reason is «another layout» are checked against the page's own <c>@layout</c>, so the reason cannot go stale.
///
/// Not covered, deliberately: a full-viewport overlay (<c>inset: 0</c>, the scrims — it has no bottom edge to be a bar) and <c>position: sticky</c>
/// (a bar inside a panel's own scroll, the panel being the host).
/// </summary>
public sealed class BottomFixedElementGuardTests
{
    private enum Kind
    {
        /// <summary>The one dock.</summary>
        Dock,

        /// <summary>The filter FAB and its fan — the one floating element above the dock (DEC-189 C3, owner 2026-11-02; boards FeedFan, Main).</summary>
        Fab,

        /// <summary>A sheet or a panel: a layer ABOVE the dock (DEC-189 C1), with its own keys at its foot (component-canon §4d).</summary>
        Sheet,

        /// <summary>A banner or a toast: transient, above the dock (C1), and it yields to the FAB (app.css, #9340).</summary>
        Banner,

        /// <summary>The page is not under MainLayout: it has no navigation dock, so its bar is the only one. Checked against its <c>@layout</c>.</summary>
        OtherLayout,

        /// <summary>The auth shell's own dock (AccountLayout), the only dock there is.</summary>
        AuthShell,
    }

    private static readonly IReadOnlyDictionary<string, Kind> Allowed = new Dictionary<string, Kind>(StringComparer.Ordinal)
    {
        ["Components/Shared/FlowDock.razor.css|.dock-wrap"] = Kind.Dock,
        ["Components/Shared/FlowDock.razor.css|.dock-fade"] = Kind.Dock,

        ["Components/Shared/FlowFilter.razor.css|.ff-fab"] = Kind.Fab,
        ["Components/Shared/FlowFilter.razor.css|.ff-fan"] = Kind.Fab,

        ["Components/Shared/FlowSheetPanel.razor.css|.fsh-sheet"] = Kind.Sheet,
        ["Components/Shared/LauncherSheet.razor.css|.ls-sheet"] = Kind.Sheet,
        ["Components/Shared/FlowMasterDetail.razor.css|.fmd--sheet.fmd-detail-open > .fmd-detail"] = Kind.Sheet,
        ["Components/Layout/MainLayout.razor.css|.flow-shell--rail ::deep .fmd.fmd-detail-open.fmd-detail-open > .fmd-detail"] = Kind.Sheet,
        ["Components/Pages/CalendarPage.razor.css|.cal-shell ::deep .fmd.fmd-detail-open.fmd-detail-open > .fmd-detail"] = Kind.Sheet,
        ["Components/Shared/FlowCalendar.razor.css|.fcal-shell--has-panel:not(.fcal-shell--panel-default) .fcal-panel"] = Kind.Sheet,
        ["Components/Pages/Account/ActivateFacetPage.razor.css|.activate-sheet.is-open"] = Kind.Sheet,

        ["Components/Shared/CookieConsent.razor.css|.cc"] = Kind.Banner,
        ["Components/Shared/InstallPrompt.razor.css|.ip"] = Kind.Banner,
        ["Components/Shared/PasskeyPrompt.razor.css|.pp"] = Kind.Banner,
        ["Components/Shared/FlowNotices.razor.css|.fn-toast"] = Kind.Banner,

        ["Components/Pages/Public/BookingPage.razor.css|.bk-sheet"] = Kind.OtherLayout,
        ["Components/Pages/Public/ConversionFormPage.razor.css|.cf-dock"] = Kind.OtherLayout,
        ["Components/Pages/Public/ConversionFormPage.razor.css|.rq-dock"] = Kind.OtherLayout,
        ["Components/Pages/Public/FeedbackPage.razor.css|.fb-dock"] = Kind.OtherLayout,
        ["Components/Pages/Public/VenuelessBookingPage.razor.css|.vlb-sheet"] = Kind.OtherLayout,
        ["Components/Pages/Account/SignInPage.razor.css|.auth-sheet"] = Kind.OtherLayout,

        ["wwwroot/css/app.css|.auth-dock"] = Kind.AuthShell,
    };

    private static readonly Regex Comments = new(@"/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex Block = new(@"([^{}]+)\{([^{}]*)\}", RegexOptions.Compiled);

    private static readonly Regex Fixed = new(@"position:\s*fixed", RegexOptions.Compiled);

    private static readonly Regex BottomOffset = new(@"(^|[;\s])bottom\s*:", RegexOptions.Compiled);

    private static readonly string WebRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    [Fact]
    public void ABottomPinnedElement_IsTheDock_TheFab_ALayerAboveIt_OrOnAPageWithoutTheDock()
    {
        var found = Scan();

        var unlisted = found.Except(Allowed.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        Assert.True(unlisted.Length == 0,
            "A selector is position: fixed with a bottom offset and is not on the list (#9340). Under MainLayout there is ONE bottom element — the dock, and from 768 px the bar at the foot " +
            "of the panel (FlowPanelActions); put the surface's keys in ShellDockState (DockContext.Keys) instead of pinning a bar of your own. If this really is a sheet, a banner, or a page " +
            $"without the dock, add it to {nameof(Allowed)} with its kind:{Environment.NewLine}{string.Join(Environment.NewLine, unlisted)}");

        var stale = Allowed.Keys.Except(found, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        Assert.True(stale.Length == 0,
            $"These entries no longer match a fixed + bottom selector — remove them so the list names what exists:{Environment.NewLine}{string.Join(Environment.NewLine, stale)}");
    }

    [Fact]
    public void AnEntryForAPageWithoutTheDock_IsOnAPageWhoseLayoutIsNotMainLayout()
    {
        var wrong = new List<string>();
        foreach (var (key, kind) in Allowed.Where(e => e.Value == Kind.OtherLayout))
        {
            var cssPath = key[..key.IndexOf('|', StringComparison.Ordinal)];
            var razor = Path.Combine(WebRoot, cssPath[..^".css".Length]);
            var layout = Regex.Match(File.ReadAllText(razor), @"^@layout\s+(\w+)", RegexOptions.Multiline);
            if (!layout.Success || layout.Groups[1].Value == "MainLayout")
                wrong.Add($"{key} — page layout: {(layout.Success ? layout.Groups[1].Value : "none")}");
        }

        Assert.True(wrong.Count == 0,
            $"The reason «the page has no dock» is false for these — they sit under MainLayout, where a bar of their own is a second dock:{Environment.NewLine}{string.Join(Environment.NewLine, wrong)}");
    }

    [Fact]
    public void TheScannerSeesTheShapesItIsMeantTo_IncludingFixedAndBottomInSeparateRules()
    {
        var found = Scan();

        // The dock: both declarations in one rule. The FAB: position in one rule, bottom in the next — a rule-by-rule read would miss it.
        Assert.Contains("Components/Shared/FlowDock.razor.css|.dock-wrap", found);
        Assert.Contains("Components/Shared/FlowFilter.razor.css|.ff-fab", found);

        // A selector that is fixed and has no bottom (a scrim, the rail) is NOT picked up, so the list stays about bars.
        Assert.DoesNotContain("Components/Shared/FlowFilter.razor.css|.ff-scrim", found);
    }

    private static HashSet<string> Scan()
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(WebRoot, "*.css", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(WebRoot, file).Replace('\\', '/');
            if (relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("bin/", StringComparison.Ordinal))
                continue;

            var fixedSelectors = new HashSet<string>(StringComparer.Ordinal);
            var bottomSelectors = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match block in Block.Matches(Comments.Replace(File.ReadAllText(file), string.Empty)))
            {
                var selectors = block.Groups[1].Value.Split(',').Select(s => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
                var body = block.Groups[2].Value;
                foreach (var selector in selectors.Where(s => s.Length > 0 && s[0] != '@'))
                {
                    if (Fixed.IsMatch(body))
                        fixedSelectors.Add(selector);
                    if (BottomOffset.IsMatch(body))
                        bottomSelectors.Add(selector);
                }
            }

            foreach (var selector in fixedSelectors.Intersect(bottomSelectors, StringComparer.Ordinal))
                found.Add($"{relative}|{selector}");
        }

        return found;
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

        throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
