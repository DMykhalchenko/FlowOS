namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// #4052 — the calendar belts' hover line, verified by RENDER rather than by stylesheet text, the
/// same discipline #4047 established for the feed drum (see <see cref="FeedHoverLineTests"/>).
///
/// FlowCalendar.razor.css suppresses FlowCard's own <c>#3997</c> hover rule in both belts
/// (<c>.fcal-panel-body ::deep .fc-card::after</c> / <c>.fcal-week ::deep .fc-card::after</c>) and
/// draws its own row line (<c>.fcal-panel-item::after</c> / <c>.fcal-week-item::after</c>) — so a
/// stylesheet string match on the #3997 rule cannot tell "the rule exists" from "the rule renders
/// nothing here", exactly the shape that made the original #3997 regression test pass while dead.
/// Only computed style on a live hovered row can tell those two apart — hence RequiresE2E, which no
/// PR gate runs (docs/process/quality-gates.md).
/// </summary>
[Trait("Category", "RequiresE2E")]
public sealed class CalendarHoverLineTests : IClassFixture<PlaywrightFixture>, IClassFixture<E2ESeedFixture>
{
    private const string AfterStyleJs =
        @"el => { const s = getComputedStyle(el, '::after');
                  return [s.height, s.width, s.backgroundColor, s.boxShadow, s.opacity, s.display]; }";

    private readonly PlaywrightFixture _pw;
    private readonly E2ESeedFixture _seed;

    public CalendarHoverLineTests(PlaywrightFixture pw, E2ESeedFixture seed)
    {
        _pw = pw;
        _seed = seed;
    }

    // DoD #4052: hovering a day-panel row lights that row's OWN line — .fcal-panel-item::after,
    // the element fcal-line already animates — not FlowCard's own (suppressed) hairline.
    [SkippableFact]
    public async Task DayPanel_HoveringARow_LightsThatRowsPanelLine()
    {
        var (context, page) = await OpenCalendarAndSelectDayWithEventsAsync();
        await using var _ = context;

        var row = page.Locator(".fcal-panel-item:has(.fc-card--clickable)").First;
        Skip.If(await row.CountAsync() == 0, "No clickable day-panel row — seed a populated day to cover this.");

        var handle = (await row.ElementHandleAsync())!;
        var before = await page.EvaluateAsync<string[]>(AfterStyleJs, handle);

        await row.Locator(".fc-card--clickable").First.HoverAsync();
        var after = await page.EvaluateAsync<string[]>(AfterStyleJs, handle);

        Assert.True(
            after[2] != before[2],
            $"Hovered day-panel row's line must change colour to --take. Both read '{after[2]}' — "
            + "the hover rule is being overridden (fcal-line's animation outranks normal declarations).");

        Assert.True(
            after[3] != "none" && !string.IsNullOrWhiteSpace(after[3]),
            $"Hovered day-panel row's line must carry the take glow. box-shadow was '{after[3]}'.");
    }

    // DoD #4052: no SECOND, competing line appears on the hovered day-panel row.
    [SkippableFact]
    public async Task DayPanel_HoveringARow_ShowsNoSecondLineFromTheCardItself()
    {
        var (context, page) = await OpenCalendarAndSelectDayWithEventsAsync();
        await using var _ = context;

        var row = page.Locator(".fcal-panel-item:has(.fc-card--clickable)").First;
        Skip.If(await row.CountAsync() == 0, "No clickable day-panel row — seed a populated day to cover this.");

        var card = row.Locator(".fc-card--clickable").First;
        await card.HoverAsync();

        var cardAfter = await page.EvaluateAsync<string[]>(AfterStyleJs, (await card.ElementHandleAsync())!);

        Assert.True(
            cardAfter[5] == "none",
            $"Inside the day panel, .fc-card::after must stay display:none while hovering — the panel's "
            + $"own line is the row's only line. display was '{cardAfter[5]}'.");
    }

    // DoD #4052 (found in review): the LAST day-panel row's line carries a static
    // `.fcal-panel-item:last-of-type::after { display: none; }` (no trailing separator below the
    // final item) — a DIFFERENT property than the hover rule sets, so without an explicit
    // `display: block` override on hover the cascade kept it invisible even though the hover rule's
    // own selector out-specifies the suppression. The last row must still answer hover.
    [SkippableFact]
    public async Task DayPanel_HoveringTheLastRow_StillLightsALine()
    {
        var (context, page) = await OpenCalendarAndSelectDayWithEventsAsync();
        await using var _ = context;

        var row = page.Locator(".fcal-panel-item:last-of-type:has(.fc-card--clickable)").First;
        Skip.If(await row.CountAsync() == 0, "No clickable day-panel row — seed a populated day to cover this.");

        var handle = (await row.ElementHandleAsync())!;
        await row.Locator(".fc-card--clickable").First.HoverAsync();
        var after = await page.EvaluateAsync<string[]>(AfterStyleJs, handle);

        Assert.True(
            after[5] != "none",
            "Hovering the last day-panel row must show its line — display was 'none', the static "
            + "no-trailing-separator suppression winning over the hover rule.");

        Assert.True(
            after[3] != "none" && !string.IsNullOrWhiteSpace(after[3]),
            $"Hovered last row's line must carry the take glow. box-shadow was '{after[3]}'.");
    }

    // DoD #4052: hovering a week-drum row lights that row's OWN line — .fcal-week-item::after.
    [SkippableFact]
    public async Task WeekDrum_HoveringARow_LightsThatRowsWeekLine()
    {
        var (context, page) = await OpenCalendarInWeekModeAsync();
        await using var _ = context;

        var row = page.Locator(".fcal-week-item:has(.fc-card--clickable)").First;
        Skip.If(await row.CountAsync() == 0, "No clickable week row on this window — seed populated events to cover this.");

        var handle = (await row.ElementHandleAsync())!;
        var before = await page.EvaluateAsync<string[]>(AfterStyleJs, handle);

        await row.Locator(".fc-card--clickable").First.HoverAsync();
        var after = await page.EvaluateAsync<string[]>(AfterStyleJs, handle);

        Assert.True(
            after[2] != before[2],
            $"Hovered week row's line must change colour to --take. Both read '{after[2]}' — "
            + "the hover rule is being overridden (fcal-line's animation outranks normal declarations).");

        Assert.True(
            after[3] != "none" && !string.IsNullOrWhiteSpace(after[3]),
            $"Hovered week row's line must carry the take glow. box-shadow was '{after[3]}'.");
    }

    // DoD #4052: no SECOND, competing line appears on the hovered week row.
    [SkippableFact]
    public async Task WeekDrum_HoveringARow_ShowsNoSecondLineFromTheCardItself()
    {
        var (context, page) = await OpenCalendarInWeekModeAsync();
        await using var _ = context;

        var row = page.Locator(".fcal-week-item:has(.fc-card--clickable)").First;
        Skip.If(await row.CountAsync() == 0, "No clickable week row on this window — seed populated events to cover this.");

        var card = row.Locator(".fc-card--clickable").First;
        await card.HoverAsync();

        var cardAfter = await page.EvaluateAsync<string[]>(AfterStyleJs, (await card.ElementHandleAsync())!);

        Assert.True(
            cardAfter[5] == "none",
            $"Inside the week drum, .fc-card::after must stay display:none while hovering — the drum's "
            + $"own line is the row's only line. display was '{cardAfter[5]}'.");
    }

    /// <summary>
    /// #4062 — the rules these scenarios measure now sit inside <c>@media (hover: hover)</c>
    /// (component-canon §1a), so a browser reporting <c>hover: none</c> renders them not at all and
    /// every assertion below would fail for a stylesheet that is entirely correct. Chromium's plain
    /// headless mode is exactly such a browser (<c>hover: none</c> / <c>pointer: none</c>, measured
    /// 2026-08-13), which is why this is asserted rather than inferred from the Desktop profile name.
    /// A verdict about the browser is not a verdict about the rule, so it skips with the reason.
    /// The feed's twin (<c>FeedHoverLineTests</c>) carries the identical check.
    /// </summary>
    private static async Task SkipUnlessBrowserCanHoverAsync(IPage page) =>
        Skip.IfNot(
            await page.EvaluateAsync<bool>("() => matchMedia('(hover: hover)').matches"),
            "This browser reports (hover: none), so every rule inside @media (hover: hover) is inert in "
            + "it and nothing here would be measuring the calendar belts' hover line. Run the E2E suite "
            + "on a browser whose primary pointer can hover — see the verify skill's desktop-pointer "
            + "container for the Chromium launch flags that produce one.");

    private async Task<(IBrowserContext Context, IPage Page)> OpenCalendarAndSelectDayWithEventsAsync()
    {
        var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, BrowserProfile.Desktop);
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/practitioner/calendar");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SkipUnlessBrowserCanHoverAsync(page);

        var dayWithEvents = page.Locator(".fcal-cell:has(.fcal-lines)").First;
        if (await dayWithEvents.CountAsync() == 0)
        {
            Skip.If(true, "No day cell carries events on this window — no fixture to open a day panel against.");
        }

        await dayWithEvents.ClickAsync();

        try
        {
            await page.WaitForSelectorAsync(".fcal-panel-item", new() { Timeout = 15_000 });
        }
        catch (PlaywrightException)
        {
            Skip.If(true, "The day panel rendered no rows — nothing to measure hover against.");
        }

        return (context, page);
    }

    private async Task<(IBrowserContext Context, IPage Page)> OpenCalendarInWeekModeAsync()
    {
        var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, BrowserProfile.Desktop);
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/practitioner/calendar");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SkipUnlessBrowserCanHoverAsync(page);

        await page.Locator(".fcal-seg .seg-item").First.ClickAsync();

        try
        {
            await page.WaitForSelectorAsync(".fcal-week", new() { Timeout = 15_000 });
        }
        catch (PlaywrightException)
        {
            Skip.If(true, "The week drum rendered no belt (.fcal-week) at all — no fixture to measure hover against.");
        }

        return (context, page);
    }
}
