using Deque.AxeCore.Playwright;

namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class AccessibilityTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public AccessibilityTests(PlaywrightFixture pw) => _pw = pw;

    [Theory]
    [InlineData("/", Theme.Light)]
    [InlineData("/", Theme.Dark)]
    [InlineData("/account/sign-in", Theme.Light)]
    [InlineData("/account/sign-in", Theme.Dark)]
    [InlineData("/account/register", Theme.Light)]
    [InlineData("/account/register", Theme.Dark)]
    public async Task PublicPage_HasNo_WcagCriticalOrSeriousViolations(string path, Theme theme)
    {
        await using var context = await _pw.Chromium.NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.Desktop, theme));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}{path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await AxeHelper.AssertNoWcagViolationsAsync(page);
    }

    [Theory]
    [InlineData("/dashboard", Theme.Light)]
    [InlineData("/dashboard", Theme.Dark)]
    [InlineData("/admin/crm", Theme.Light)]
    [InlineData("/admin/crm", Theme.Dark)]
    [InlineData("/admin/schedule/new", Theme.Light)]
    [InlineData("/admin/schedule/new", Theme.Dark)]
    public async Task AuthenticatedPage_HasNo_WcagCriticalOrSeriousViolations(string path, Theme theme)
    {
        var email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
        var password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        await using var context = await _pw.Chromium.NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.Desktop, theme));
        var page = await context.NewPageAsync();

        await SignInAsync(page, email, password);
        await page.GotoAsync($"{_pw.BaseUrl}{path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await AxeHelper.AssertNoWcagViolationsAsync(page);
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
            url => url.Contains("/dashboard") || url.Contains("/admin"),
            new() { Timeout = 15_000 });
    }
}
