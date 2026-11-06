namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// #4663 — RentChargesPage rendered CollaborationsPage's `.cl-*` class NAMES with no stylesheet
/// behind them: Blazor CSS isolation scopes a `.razor.css` to the component that declares it, and
/// RentChargesPage had none of its own. Measured live 2026-08-28: `.cl-page` computed
/// `max-width: none` and the element carried no scope attribute at all. The root is `.cl-page` since
/// #9638 (MainLayout's K4a rule keys on it).
///
/// No component test can catch this — bUnit/AngleSharp renders markup without applying any
/// stylesheet, scoped or otherwise, so a class with no rules behind it and a class with real rules
/// look identical to <see cref="ScopedCssRenderGuard"/> unless both owning and borrowing components
/// render in the SAME pass (they don't — these are two separate routes). Only a live computed style
/// can tell "borrowed, unstyled" apart from "owns its own rule" — hence RequiresE2E.
/// </summary>
[Trait("Category", "RequiresE2E")]
public sealed class RentChargesPageScopedCssTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public RentChargesPageScopedCssTests(PlaywrightFixture pw) => _pw = pw;

    [SkippableFact]
    public async Task RentChargesPage_ClPage_HasNoWidthCap()
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(
            _pw, BrowserProfile.Desktop);
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/practitioner/rent-charges");
        await page.WaitForSelectorAsync(".cl-page");

        var maxWidth = await page.EvaluateAsync<string>(
            "() => getComputedStyle(document.querySelector('.cl-page')).maxWidth");

        // #9638 — the column is the rail plate's right edge + 36 to the right edge (D52-K4a), not a 900 px cap.
        Assert.Equal("none", maxWidth);
    }

    [SkippableFact]
    public async Task RentChargesPage_ClPage_CarriesAScopeAttribute()
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(
            _pw, BrowserProfile.Desktop);
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/practitioner/rent-charges");
        await page.WaitForSelectorAsync(".cl-page");

        var hasScopeAttribute = await page.EvaluateAsync<bool>(
            @"() => Array.from(document.querySelector('.cl-page').attributes)
                         .some(a => /^b-[a-z0-9]+$/.test(a.name))");

        Assert.True(hasScopeAttribute, ".cl-page must carry a Blazor CSS-isolation scope attribute — "
            + "its absence is exactly how a borrowed, unstyled class was invisible before #4663.");
    }
}
