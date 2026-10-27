namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// #6241 — the feed drum's bottom tone-fade (.fd, FeedPage.razor.css) is computed as a PERCENTAGE
/// of .fd's OWN rendered box height. That box only stretches to fill the available scroll area when
/// its flex ancestors (.fmd/.fmd-master, FlowMasterDetail.razor.css) are given a growable height —
/// scoped to the feed alone, since every other FlowMasterDetail consumer stays content-sized. Before
/// that fix, a SHORT list's .fd box ended wherever its own content ended (mid-screen), well above the
/// floating dock (.dock-wrap) rather than just above it, as intended.
///
/// A CSS `mask` gradient has no reliable computed-style read, so this asserts the GEOMETRY the fix
/// guarantees instead — measured LIVE (flowos-qualityassurance host, 2026-09-25) against a real short
/// (1-row) list: .fd's bottom must land within .flow-content's own reserved dock-clearance padding of
/// the dock's top, not .flow-content's outer edge. .flow-content reserves that padding specifically so
/// content never renders under the dock (`.flow-content:has(.me-feed) { padding-bottom: ... dock-h }`,
/// app.css) — the fix fills .fd to the padding's INNER edge, not past the dock into the padding itself,
/// so asserting against .flow-content's outer bottom is systematically ~100-115px too strict (measured:
/// a correctly-fixed 1-row list sits 46px above the dock and FAILS that stricter assertion). Pre-fix,
/// the same 1-row list measured 284px above the dock — the defect this test exists to catch.
/// </summary>
[Trait("Category", "RequiresE2E")]
public sealed class FeedBottomFadeGeometryTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public FeedBottomFadeGeometryTests(PlaywrightFixture pw) => _pw = pw;

    [SkippableFact]
    public async Task FeedDrum_OnAShortPeriodFilteredList_StretchesToTheScrollAreasBottom()
    {
        var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, BrowserProfile.IPhone15);
        await using var _ = context;
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/me/feed");
        await page.WaitForSelectorAsync(".flow-content", new() { Timeout = 15_000 });

        // "Сьогодні" — the first option of the filter's «Період» card (FeedPeriod.Today) — is the
        // narrowest period on offer, collapsing the active group to the handful-of-rows shape #6241
        // was reported against ("a host with 1-3 upcoming Заняття"). A phone reaches it through the FAB: the fan
        // lists «Пошук» first and «Період» second where the cell has a «зараз» axis (FlowFilter spec → fan order).
        // Not every cell offers it, so a miss here just leaves the default period.
        var fab = page.Locator(".ff-fab");
        if (await fab.CountAsync() > 0)
        {
            await fab.ClickAsync();
            var categories = page.Locator(".ff-fan .ff-cat");
            if (await categories.CountAsync() > 1)
            {
                await categories.Nth(1).ClickAsync();
                var today = page.Locator(".ff-card .ff-option").First;
                if (await today.CountAsync() > 0)
                {
                    await today.ClickAsync();
                }
            }
        }

        try
        {
            await page.WaitForSelectorAsync(".fd", new() { Timeout = 15_000 });
        }
        catch (PlaywrightException)
        {
            Skip.If(
                true,
                "The narrowed period rendered no belt (.fd) at all — an empty state has nothing to "
                + "measure this invariant against. Seed a feed with at least one short-lived item to "
                + "cover this.");
        }

        // FlowDock renders from a sibling part of the layout tree — wait for it explicitly rather than
        // assuming it's already committed just because .fd is.
        await page.WaitForSelectorAsync(".dock-wrap", new() { Timeout = 15_000 });

        var geometry = await page.EvaluateAsync<double[]?>(
            @"() => {
                const fd = document.querySelector('.fd');
                const dock = document.querySelector('.dock-wrap');
                const fc = document.querySelector('.flow-content');
                if (!fd || !dock || !fc) return null;
                const r = fd.getBoundingClientRect();
                const d = dock.getBoundingClientRect();
                const reservedPx = parseFloat(getComputedStyle(fc).paddingBottom) || 0;
                return [r.bottom, d.top, reservedPx];
            }");

        Assert.NotNull(geometry);
        var fdBottom = geometry![0];
        var dockTop = geometry[1];
        var reservedClearancePx = geometry[2];
        var gapToDock = dockTop - fdBottom;

        AssertGapWithinReservedClearance(gapToDock, reservedClearancePx, fdBottom, dockTop);
    }

    // #6241 follow-up — the ≥880px override that keeps `.fmd-master` a flex column while a detail is
    // open (FeedPage.razor.css, `@media (min-width: 880px) { .me-shell.me-feed ::deep
    // .fmd.fmd-detail-open > .fmd-master { display: flex; } }`) wins today only by out-specificity-ing
    // FlowMasterDetail.razor.css's own `display: block` rule for the same state. That is a fight the
    // NEXT edit to either file could silently re-lose, and the test above never opens a detail pane at
    // all (IPhone15 is under the 880px breakpoint besides), so it cannot catch a regression here.
    [SkippableFact]
    public async Task FeedDrum_WithADetailOpenOnDesktop_MasterPaneStaysAFlexColumn()
    {
        var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, BrowserProfile.DesktopWide);
        await using var _ = context;
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/me/feed");
        await page.WaitForSelectorAsync(".flow-content", new() { Timeout = 15_000 });

        var openableRow = page.Locator(".fd-item .fc-card--clickable").First;
        Skip.If(
            await openableRow.CountAsync() == 0,
            "No openable belt row on this feed — seed a feed with at least one bookable item to cover "
            + "the detail-open state this test targets.");

        await openableRow.ClickAsync();

        try
        {
            await page.WaitForSelectorAsync(".fmd.fmd-detail-open", new() { Timeout = 15_000 });
        }
        catch (PlaywrightException)
        {
            Skip.If(
                true,
                "Opening the row did not reach FlowMasterDetail's detail-open state (it may have "
                + "navigated to a dedicated page instead, e.g. a reflection-closure row) — nothing to "
                + "measure the wide-mode override against from this row.");
        }

        var display = await page.EvaluateAsync<string?>(
            @"() => {
                const master = document.querySelector('.fmd.fmd-detail-open > .fmd-master');
                return master ? getComputedStyle(master).display : null;
            }");

        Assert.Equal(
            "flex",
            display switch
            {
                null => "(.fmd-master not found)",
                var d => d,
            });
    }

    private static void AssertGapWithinReservedClearance(
        double gapToDock, double reservedClearancePx, double fdBottom, double dockTop)
    {
        // Upper bound: the gap must fit inside .flow-content's own reserved dock-clearance padding —
        // the zone the fix fills .fd up to — not spill into genuinely empty page space beyond it.
        // Pre-fix, the same 1-row seed measured a 284px gap here (comfortably outside the ~97px
        // reserved zone); post-fix, 46px (comfortably inside it).
        Assert.True(
            gapToDock <= reservedClearancePx,
            $".fd's bottom must land within .flow-content's reserved dock-clearance padding of the "
            + $"dock's top, not float in genuinely empty page space above it — its bottom-fade mask is "
            + $"a percentage of THIS box's height, so a short list whose box doesn't stretch fades well "
            + $"before the dock instead of just above it. .fd bottom={fdBottom}, dock top={dockTop} "
            + $"(gap {gapToDock}px), .flow-content reserved clearance={reservedClearancePx}px.");

        // Lower bound: a negative gap means .fd's bottom has passed the dock's own top — rows would
        // render behind the floating dock instead of fading out above it. -5px tolerance for sub-pixel
        // layout rounding, not for the defect itself.
        Assert.True(
            gapToDock >= -5,
            $".fd's bottom must not reach past the dock's top on this short, period-narrowed list — "
            + $"that would render rows behind the floating dock. .fd bottom={fdBottom}, dock "
            + $"top={dockTop} (gap {gapToDock}px).");
    }
}
