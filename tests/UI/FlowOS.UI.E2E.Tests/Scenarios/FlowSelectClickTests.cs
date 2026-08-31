namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class FlowSelectClickTests : IClassFixture<PlaywrightFixture>, IClassFixture<E2ESeedFixture>
{
    private readonly PlaywrightFixture _pw;
    private readonly E2ESeedFixture _seed;

    public FlowSelectClickTests(PlaywrightFixture pw, E2ESeedFixture seed)
    {
        _pw = pw;
        _seed = seed;
    }

    // #4803 — a real mousedown on a FlowSelect option (not itself focusable) blurred the trigger
    // button BEFORE the click event fired: mousedown -> focusout -> OnFocusOut closes the list ->
    // Blazor re-renders and removes the <li> -> the click meant for that option lands on nothing (or
    // a re-opened trigger). Several attempts were needed to register a selection. This is the one test
    // class that can actually catch the regression: Playwright's ClickAsync dispatches a real
    // mousedown+mouseup+click sequence, the same one a live mouse produces, while bUnit's synthetic
    // .Click() bypasses focus/blur entirely and would pass whether or not the race exists.
    [SkippableFact]
    public async Task InstructorPicker_SelectsOnASingleClick()
    {
        Skip.IfNot(_seed.Data.IsAvailable, E2ESeedFixture.UnavailableReason);

        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, BrowserProfile.Desktop);
        var page = await context.NewPageAsync();
        await page.GotoAsync($"{_pw.BaseUrl}/admin/schedule/new");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var trigger = page.Locator(".fs:has(select[name='slot-instructor']) .fs-trigger");
        await Expect(trigger).ToBeVisibleAsync(new() { Timeout = 8_000 });

        await trigger.ClickAsync();
        var option = page.Locator(
            ".fs:has(select[name='slot-instructor']) .fs-list .fs-opt",
            new() { HasTextString = _seed.Data.InstructorName });
        await Expect(option).ToBeVisibleAsync(new() { Timeout = 5_000 });

        await option.ClickAsync();

        // ONE click, no retry. If the focusout race regresses, the trigger keeps showing the
        // placeholder instead of the seeded instructor's name.
        await Expect(trigger).ToContainTextAsync(_seed.Data.InstructorName, new() { Timeout = 3_000 });
    }
}
