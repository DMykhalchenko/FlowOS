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

    [Fact]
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

    [Fact]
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

    [Fact]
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

    [Fact]
    public async Task AuthenticatedFeedPage_Dock_HasNoBoxShadow()
    {
        var email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
        var password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        await using var context = await _pw.WebKit.NewContextAsync(
            BrowserProfiles.ForProfile(BrowserProfile.IPhone15));
        var page = await context.NewPageAsync();
        await SignInAsync(page, email, password);

        await page.WaitForSelectorAsync(".dock");

        var shadow = await page.EvaluateAsync<string>(
            "() => getComputedStyle(document.querySelector('.dock')).boxShadow");

        Assert.True(
            string.IsNullOrWhiteSpace(shadow) || shadow == "none",
            $".dock must have no box-shadow (lightness principle). Found: {shadow}");
    }

    [Fact]
    public async Task AuthenticatedFeedPage_Dock_HasBackdropFilter()
    {
        var email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
        var password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        await using var context = await _pw.WebKit.NewContextAsync(
            BrowserProfiles.ForProfile(BrowserProfile.IPhone15));
        var page = await context.NewPageAsync();
        await SignInAsync(page, email, password);

        await page.WaitForSelectorAsync(".dock");

        var filter = await page.EvaluateAsync<string>(
            @"() => getComputedStyle(document.querySelector('.dock')).backdropFilter
                   || getComputedStyle(document.querySelector('.dock')).webkitBackdropFilter
                   || ''");

        Assert.True(
            filter.Contains("blur", StringComparison.OrdinalIgnoreCase),
            $".dock must have backdrop-filter: blur(...). Found: '{filter}'");
    }

    private async Task SignInAsync(IPage page, string email, string password)
    {
        await page.GotoAsync($"{_pw.BaseUrl}/account/sign-in");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.Locator("summary.auth-method").ClickAsync();
        await page.FillAsync("input[type=email], input[name=email]", email);
        await page.FillAsync("input[type=password], input[name=password]", password);
        await page.Locator("button[type=submit]").ClickAsync();
        await page.WaitForURLAsync(
            url => url.Contains("/me/feed") || url.Contains("/dashboard") || url.Contains("/admin"),
            new() { Timeout = 15_000 });
    }
}
