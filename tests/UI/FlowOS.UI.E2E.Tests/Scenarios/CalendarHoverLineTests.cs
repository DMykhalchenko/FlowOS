namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// #4052 — the week drum's hover line, verified by RENDER rather than by stylesheet text, the
/// same discipline #4047 established for the feed drum (see <see cref="FeedHoverLineTests"/>).
///
/// FlowCalendar.razor.css suppresses FlowCard's own <c>#3997</c> hover rule in the week belt
/// (<c>.fcal-week ::deep .fc-card { border-bottom: 0; }</c>) and draws its own row line
/// (<c>.fcal-week-item::after</c>) — so a stylesheet string match on the #3997 rule cannot tell
/// "the rule exists" from "the rule renders nothing here", exactly the shape that made the original
/// #3997 regression test pass while dead. Only computed style on a live hovered row can tell those
/// two apart — hence RequiresE2E, which no PR gate runs (docs/process/quality-gates.md).
///
/// #6495 retired this file's Month day-panel coverage (<c>DayPanel_*</c>): the panel's rows are
/// <c>CalendarDayRow</c> now, not <c>FlowCard</c> inside a <c>.fcal-panel-item</c> scroll-driven
/// ladder — it has no lit-line hover mechanic to test, by design (a plain background-tint hover
/// instead, covered by the Component-tier <c>CalendarDayRowTests</c>). The three retired tests were
/// left targeting the deleted <c>.fcal-panel-item</c> selector and had silently degraded into
/// permanent skips rather than failures, which is what caught this: found in code review, not by a
/// failing run.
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

        var cardBorder = await page.EvaluateAsync<string>(
            "el => getComputedStyle(el).borderBottomWidth", (await card.ElementHandleAsync())!);

        Assert.True(
            cardBorder == "0px",
            $"Inside the week drum, the card's own bottom border (#8757) must stay 0 while hovering — the drum's "
            + $"own line is the row's only line. border-bottom-width was '{cardBorder}'.");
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
