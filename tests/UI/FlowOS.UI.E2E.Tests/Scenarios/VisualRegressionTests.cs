namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class VisualRegressionTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public VisualRegressionTests(PlaywrightFixture pw) => _pw = pw;

    // Public pages: landing + sign-in — 2 pages × 2 profiles × 2 themes = 8 baselines
    [Theory]
    [InlineData("/", "landing", BrowserProfile.Desktop, Theme.Light)]
    [InlineData("/", "landing", BrowserProfile.Desktop, Theme.Dark)]
    [InlineData("/", "landing", BrowserProfile.IPhone15, Theme.Light)]
    [InlineData("/", "landing", BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.Desktop, Theme.Light)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.Desktop, Theme.Dark)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.IPhone15, Theme.Light)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.IPhone15, Theme.Dark)]
    public async Task PublicPage_MatchesBaseline(string path, string name, BrowserProfile profile, Theme theme)
    {
        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile, theme));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}{path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await VisualRegressionHelper.AssertMatchesBaselineAsync(page, name, profile, theme);
    }

    // Authenticated pages: dashboard (overview) + client list (list) + create-slot (form)
    // 3 pages × 2 profiles × 2 themes = 12 baselines
    [Theory]
    [InlineData("/dashboard", "dashboard", BrowserProfile.Desktop, Theme.Light)]
    [InlineData("/dashboard", "dashboard", BrowserProfile.Desktop, Theme.Dark)]
    [InlineData("/dashboard", "dashboard", BrowserProfile.IPhone15, Theme.Light)]
    [InlineData("/dashboard", "dashboard", BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.Desktop, Theme.Light)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.Desktop, Theme.Dark)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.IPhone15, Theme.Light)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.Desktop, Theme.Light)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.Desktop, Theme.Dark)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.IPhone15, Theme.Light)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.IPhone15, Theme.Dark)]
    public async Task AuthenticatedPage_MatchesBaseline(string path, string name, BrowserProfile profile, Theme theme)
    {
        var email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
        var password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile, theme));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/account/sign-in");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.Locator("summary.auth-method").ClickAsync();
        await page.FillAsync("input[type=email], input[name=email]", email);
        await page.FillAsync("input[type=password], input[name=password]", password);
        await page.Locator("button[type=submit]").ClickAsync();
        await page.WaitForURLAsync(
            url => url.Contains("/dashboard") || url.Contains("/admin"),
            new() { Timeout = 15_000 });

        await page.GotoAsync($"{_pw.BaseUrl}{path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await VisualRegressionHelper.AssertMatchesBaselineAsync(page, name, profile, theme);
    }
}
