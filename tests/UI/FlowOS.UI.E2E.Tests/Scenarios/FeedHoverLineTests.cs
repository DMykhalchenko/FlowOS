namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// #4047 — the belt row's hover line, verified by RENDER rather than by stylesheet text.
///
/// This class exists because the #3997 regression test could not fail for the defect it was
/// written against: it string-matched <c>.fc-card--clickable:hover::after</c> in FlowCard's
/// stylesheet, while FeedPage.razor.css hides that pseudo-element on every production FlowCard
/// (<c>.fd ::deep .fc-card::after { display: none; }</c>). The rule existed, rendered nothing,
/// and the test passed. Only computed style on a live hovered row can tell those two apart —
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
        var page = await OpenFeedAsync();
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
    // that pseudo-element must stay suppressed — otherwise the row shows two lit lines at once.
    [SkippableFact]
    public async Task FeedBelt_HoveringARow_ShowsNoSecondLineFromTheCardItself()
    {
        var page = await OpenFeedAsync();
        var row = page.Locator(".fd-item:has(.fc-card--clickable)").First;

        Skip.If(
            await row.CountAsync() == 0,
            "No clickable belt row on this feed — seed a populated feed to cover this.");

        var card = row.Locator(".fc-card--clickable").First;
        await card.HoverAsync();

        var cardAfter = await page.EvaluateAsync<string[]>(AfterStyleJs, (await card.ElementHandleAsync())!);

        Assert.True(
            cardAfter[5] == "none",
            $"Inside the belt, .fc-card::after must stay display:none while hovering — the belt's own "
            + $"line is the row's only line. display was '{cardAfter[5]}'.");
    }

    // DoD #4047: the CURRENT focus row is already lit, so hover must set the values it already
    // holds — one line, no stacked second glow.
    [SkippableFact]
    public async Task FeedBelt_HoveringTheFocusRow_DoesNotStackASecondGlow()
    {
        var page = await OpenFeedAsync();
        var row = page.Locator(".fd-item[data-fd-now]:has(.fc-card--clickable)").First;

        Skip.If(
            await row.CountAsync() == 0,
            "This feed renders no data-fd-now row with a clickable card — nothing to cover here.");

        var handle = (await row.ElementHandleAsync())!;
        await row.Locator(".fc-card--clickable").First.HoverAsync();
        var after = await page.EvaluateAsync<string[]>(AfterStyleJs, handle);

        Assert.True(after[0] == "2px", $"Focus row's line must stay at the lit 2px. Was '{after[0]}'.");

        // One shadow, not two: a stacked glow would render as a comma-separated shadow list.
        Assert.True(
            !after[3].Contains("), rgb", StringComparison.Ordinal)
            && !after[3].Contains("), rgba", StringComparison.Ordinal),
            $"Focus row must not stack a second glow on hover. box-shadow was '{after[3]}'.");
    }

    private async Task<IPage> OpenFeedAsync()
    {
        var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, BrowserProfile.Desktop);
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/me/feed");
        await page.WaitForSelectorAsync(".fd-item");

        return page;
    }
}
