namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// #4047 — the belt row's hover line, verified by RENDER rather than by stylesheet text.
///
/// This class exists because the #3997 regression test could not fail for the defect it was
/// written against: it string-matched <c>.fc-card--clickable:hover::after</c> in FlowCard's
/// stylesheet, while FeedPage.razor.css hides that pseudo-element on every FlowCard in the feed
/// belt (<c>.fd ::deep .fc-card::after { display: none; }</c>). The rule existed, rendered nothing,
/// and the test passed. (FlowCalendar suppresses the same pseudo-element for its own two belts, so
/// the rule is still dead there — a separate surface with its own lit values, tracked separately.) Only computed style on a live hovered row can tell those two apart —
/// hence RequiresE2E, which no PR gate runs (docs/process/quality-gates.md).
/// </summary>
[Trait("Category", "RequiresE2E")]
public sealed class FeedHoverLineTests : IClassFixture<PlaywrightFixture>
{
    private const string AfterStyleJs =
        @"el => { const s = getComputedStyle(el, '::after');
                  return [s.height, s.width, s.backgroundColor, s.boxShadow, s.opacity, s.display]; }";

    private readonly PlaywrightFixture _pw;

    public FeedHoverLineTests(PlaywrightFixture pw) => _pw = pw;

    // DoD #4047: hovering a NON-focus row lights that row's OWN line — the belt's .fd-item::after,
    // the element the drum already animates — and nothing else on the row changes.
    [SkippableFact]
    public async Task FeedBelt_HoveringANonFocusRow_LightsThatRowsBeltLine()
    {
        var (context, page) = await OpenFeedAsync();
        await using var _ = context;
        var row = page.Locator(".fd-item:not([data-fd-now]):has(.fc-card--clickable)").First;

        Skip.If(
            await row.CountAsync() == 0,
            "No clickable non-focus belt row on this feed — seed a populated feed to cover this.");

        var handle = (await row.ElementHandleAsync())!;
        var before = await page.EvaluateAsync<string[]>(AfterStyleJs, handle);

        await row.Locator(".fc-card--clickable").First.HoverAsync();
        var after = await page.EvaluateAsync<string[]>(AfterStyleJs, handle);

        Assert.True(
            after[0] == "2px",
            $"Hovered row's .fd-item::after height must be 2px (the drum's lit state). Was '{after[0]}', "
            + $"unhovered '{before[0]}' — a rule that never reaches the element leaves these equal.");

        Assert.True(
            after[3] != "none" && !string.IsNullOrWhiteSpace(after[3]),
            $"Hovered row's line must carry the take glow. box-shadow was '{after[3]}'.");

        Assert.True(
            after[2] != before[2],
            $"Hovered row's line must change colour to --take. Both read '{after[2]}' — "
            + "the hover rule is being overridden (fd-line's animation outranks normal declarations).");
    }

    // DoD #4047: no SECOND, competing line appears on the hovered row. FlowCard keeps its own
    // #3997 hover rule for the (supported, currently unused) non-belt case, and inside the belt
    // the card's own bottom border must stay suppressed — otherwise the row shows two lit lines at once.
    [SkippableFact]
    public async Task FeedBelt_HoveringARow_ShowsNoSecondLineFromTheCardItself()
    {
        var (context, page) = await OpenFeedAsync();
        await using var _ = context;
        var row = page.Locator(".fd-item:has(.fc-card--clickable)").First;

        Skip.If(
            await row.CountAsync() == 0,
            "No clickable belt row on this feed — seed a populated feed to cover this.");

        var card = row.Locator(".fc-card--clickable").First;
        await card.HoverAsync();

        var cardBorder = await page.EvaluateAsync<string>(
            "el => getComputedStyle(el).borderBottomWidth", (await card.ElementHandleAsync())!);

        Assert.True(
            cardBorder == "0px",
            $"Inside the belt, the card's own bottom border (#8757: FlowCard's one flat line) must stay 0 while "
            + $"hovering — the belt's own line is the row's only line. border-bottom-width was '{cardBorder}'.");
    }

    // DoD #4047: the CURRENT focus row is already lit, so hover must set the values it already
    // holds — one line, no stacked second glow.
    [SkippableFact]
    public async Task FeedBelt_HoveringTheFocusRow_DoesNotStackASecondGlow()
    {
        var (context, page) = await OpenFeedAsync();
        await using var _ = context;
        var row = page.Locator(".fd-item[data-fd-now]:has(.fc-card--clickable)").First;

        Skip.If(
            await row.CountAsync() == 0,
            "This feed renders no data-fd-now row with a clickable card — nothing to cover here.");

        var handle = (await row.ElementHandleAsync())!;
        await row.Locator(".fc-card--clickable").First.HoverAsync();
        var after = await page.EvaluateAsync<string[]>(AfterStyleJs, handle);

        Assert.True(after[0] == "2px", $"Focus row's line must stay at the lit 2px. Was '{after[0]}'.");

        // ONE shadow, not a list. getComputedStyle serializes box-shadow COLOUR-FIRST
        // ("rgba(…) 0px 0px 9px 0px"), so a stacked pair reads "…0px, rgba(…" — the separator to
        // look for is "px, rgb", never "), rgb". The first draft of this assertion searched for the
        // latter, which cannot occur, so it passed for every possible value: the same non-falsifiable
        // guard this whole class exists to retire, reintroduced in the file arguing against it.
        Assert.True(
            !after[3].Contains("px, rgb", StringComparison.Ordinal),
            $"Focus row must not stack a second glow on hover. box-shadow was '{after[3]}'.");
    }

    // Returns the context too: the sibling scenarios `await using` it, and a helper that hands back
    // only the page keeps every context alive until the fixture disposes.
    private async Task<(IBrowserContext Context, IPage Page)> OpenFeedAsync()
    {
        var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, BrowserProfile.Desktop);
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/me/feed");

        // Wait for the BELT, not for a row. Waiting on `.fd-item` turns an empty feed — a normal
        // state for several groups — into a 30s TimeoutException, i.e. a FAILURE, which is exactly
        // what the Skip.If checks below exist to avoid reporting.
        try
        {
            await page.WaitForSelectorAsync(".fd", new() { Timeout = 15_000 });
        }
        catch (PlaywrightException)
        {
            Skip.If(true, "The feed rendered no belt (.fd) at all — no fixture to measure hover against.");
        }

        // #4053 — the rules below now sit inside `@media (hover: hover)` (component-canon §1a), so a
        // browser that reports `hover: none` renders them not at all and every assertion here would
        // fail for a stylesheet that is entirely correct. That is the mirror of the defect this class
        // was written for: #3997's test could not FAIL for its defect; this one could not PASS. Neither
        // is a measurement of the rule, so it skips with the reason rather than returning a verdict
        // about the browser. Chromium's plain headless mode is exactly such a browser (it reports
        // `hover: none` / `pointer: none`, measured 2026-08-13), which is why this is asserted rather
        // than assumed from the profile name.
        Skip.IfNot(
            await page.EvaluateAsync<bool>("() => matchMedia('(hover: hover)').matches"),
            "This browser reports (hover: none), so every rule inside @media (hover: hover) is inert in "
            + "it and nothing here would be measuring the hover line. Run the E2E suite on a browser "
            + "whose primary pointer can hover — see the verify skill's desktop-pointer container for "
            + "the Chromium launch flags that produce one.");

        return (context, page);
    }
}
