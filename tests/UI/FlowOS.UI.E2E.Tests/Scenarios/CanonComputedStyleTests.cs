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

        await page.GotoAsync($"{_pw.BaseUrl}/account/sign-in");
        await page.WaitForSelectorAsync(".lf-input");

        var fontSizePx = await page.EvaluateAsync<double>(
            "() => parseFloat(getComputedStyle(document.querySelector('.lf-input')).fontSize)");

        Assert.True(
            fontSizePx >= 16,
            $".lf-input computed font-size is {fontSizePx}px — must be >=16px to prevent iOS Safari auto-zoom");
    }

    // ── Frosted zone: no box-shadow (TRC-UI-LIGHTNESS-001) ───────────────────

    [SkippableFact]
    public async Task SignInPage_FlowPlate_HasNoBoxShadow()
    {
        await using var context = await _pw.WebKit.NewContextAsync(
            BrowserProfiles.ForProfile(BrowserProfile.IPhone15));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/account/sign-in");
        await page.WaitForSelectorAsync(".fp");

        var shadows = await page.EvaluateAsync<string[]>(
            @"() => Array.from(document.querySelectorAll('.fp'))
                         .map(el => getComputedStyle(el).boxShadow)");

        var violations = shadows
            .Where(s => !string.IsNullOrWhiteSpace(s) && s != "none")
            .ToArray();

        Assert.True(
            violations.Length == 0,
            $"FlowPlate (.fp) elements must have no box-shadow (lightness principle). " +
            $"Found: {string.Join(", ", violations)}");
    }

    // ── Frosted disc: backdrop-filter present (TRC-UI-CONTROLS-001) ──────────

    [SkippableFact]
    public async Task SignInPage_FlowPlate_HasBackdropFilter()
    {
        await using var context = await _pw.WebKit.NewContextAsync(
            BrowserProfiles.ForProfile(BrowserProfile.IPhone15));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/account/sign-in");
        await page.WaitForSelectorAsync(".fp");

        var filters = await page.EvaluateAsync<string[]>(
            @"() => Array.from(document.querySelectorAll('.fp'))
                         .map(el => getComputedStyle(el).backdropFilter
                               || getComputedStyle(el).webkitBackdropFilter
                               || '')");

        Assert.True(
            filters.Any(f => f.Contains("blur", StringComparison.OrdinalIgnoreCase)),
            ".fp (FlowPlate / frosted disc) must have backdrop-filter: blur(...) to achieve frosted glass effect");
    }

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

        var filter = await page.EvaluateAsync<string>(
            @"() => getComputedStyle(document.querySelector('.dock')).backdropFilter
                   || getComputedStyle(document.querySelector('.dock')).webkitBackdropFilter
                   || ''");

        Assert.True(
            filter.Contains("blur", StringComparison.OrdinalIgnoreCase),
            $".dock must have backdrop-filter: blur(...). Found: '{filter}'");
    }

}
