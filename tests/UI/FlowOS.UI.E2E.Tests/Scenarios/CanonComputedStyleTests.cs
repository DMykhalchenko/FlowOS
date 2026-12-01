namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// Tier-3 canon guard: computed-style checks for render-only rules that static analysis
/// cannot verify. Covers TRC-UI-CONTROLS-001 (input font-size) and TRC-UI-LIGHTNESS-001
/// (no box-shadow on frosted zones, backdrop-filter on frosted disc).
/// </summary>
[Trait("Category", "RequiresE2E")]
public sealed class CanonComputedStyleTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public CanonComputedStyleTests(PlaywrightFixture pw) => _pw = pw;

    // ── Input size (#1533) ────────────────────────────────────────────────────

    [SkippableFact]
    public async Task SignInPage_LfInput_ComputedFontSize_IsAtLeast16px()
    {
        await using var context = await _pw.WebKit.NewContextAsync(
            BrowserProfiles.ForProfile(BrowserProfile.IPhone15));
        var page = await context.NewPageAsync();

        // #11452: the first `.lf-input` in the DOM is a hidden field of a step not shown; measure the field the visitor types in —
        // the email field of the auth sheet. This is a phone profile, whose door opens on the choice screen (board Welcome);
        // `?method=email` is how the page itself opens the sheet from there.
        await page.GotoAsync($"{_pw.BaseUrl}/account/sign-in?method=email");
        await page.WaitForSelectorAsync(".auth-sheet #af-email .lf-input");

        var fontSizePx = await page.EvaluateAsync<double>(
            "() => parseFloat(getComputedStyle(document.querySelector('.auth-sheet #af-email .lf-input')).fontSize)");

        Assert.True(
            fontSizePx >= 16,
            $".lf-input computed font-size is {fontSizePx}px — must be >=16px to prevent iOS Safari auto-zoom");
    }

    // #11452: the two FlowPlate (`.fp`) checks of the sign-in page were deleted — the sign-in door draws no FlowPlate any more
    // (SignInPage.razor), so they waited 30 s for an element that cannot appear. FlowPlate's own rule lives in FlowPlate.razor.css.

    // ── Dock: no box-shadow, backdrop-filter present (auth-gated) ────────────

    [SkippableFact]
    public async Task AuthenticatedFeedPage_Dock_HasNoBoxShadow()
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(
            _pw, BrowserProfile.IPhone15);
        var page = await context.NewPageAsync();

        // The retired private helper left the browser on the feed as a side effect of its
        // post-sign-in URL wait. AuthHelper hands back a session, not a location, so the page
        // this test is named for has to be asked for explicitly.
        await page.GotoAsync($"{_pw.BaseUrl}/me/feed");
        await page.WaitForSelectorAsync(".dock");

        var shadow = await page.EvaluateAsync<string>(
            "() => getComputedStyle(document.querySelector('.dock')).boxShadow");

        Assert.True(
            string.IsNullOrWhiteSpace(shadow) || shadow == "none",
            $".dock must have no box-shadow (lightness principle). Found: {shadow}");
    }

    [SkippableFact]
    public async Task AuthenticatedFeedPage_Dock_HasBackdropFilter()
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(
            _pw, BrowserProfile.IPhone15);
        var page = await context.NewPageAsync();

        // The retired private helper left the browser on the feed as a side effect of its
        // post-sign-in URL wait. AuthHelper hands back a session, not a location, so the page
        // this test is named for has to be asked for explicitly.
        await page.GotoAsync($"{_pw.BaseUrl}/me/feed");
        await page.WaitForSelectorAsync(".dock");

        // #11452: the frosted pill is the dock WITH keys (`.dock--keys`); a dock without keys is transparent with
        // `backdrop-filter: none` by design (FlowDock.razor.css, `.dock:not(.dock--keys)`). Assert the rule for each case.
        var docks = await page.EvaluateAsync<string[]>(
            @"() => Array.from(document.querySelectorAll('.dock')).map(d =>
                   (d.classList.contains('dock--keys') ? 'keys:' : 'bare:')
                   + (getComputedStyle(d).backdropFilter || getComputedStyle(d).webkitBackdropFilter || ''))");

        Assert.NotEmpty(docks);
        foreach (var dock in docks)
        {
            var hasBlur = dock.Contains("blur", StringComparison.OrdinalIgnoreCase);
            Assert.True(
                dock.StartsWith("keys:", StringComparison.Ordinal) ? hasBlur : !hasBlur,
                $"a dock with keys is frosted (blur), a dock without keys is not. Found: '{dock}'");
        }
    }

}
