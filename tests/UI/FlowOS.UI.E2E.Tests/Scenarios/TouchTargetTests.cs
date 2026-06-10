namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class TouchTargetTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public TouchTargetTests(PlaywrightFixture pw) => _pw = pw;

    [Theory]
    [InlineData("/")]
    [InlineData("/account/sign-in")]
    [InlineData("/account/register")]
    public async Task PublicPage_AllInteractiveElements_Meet44pxTouchTarget(string path)
    {
        await using var context = await _pw.WebKit.NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.IPhone15));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}{path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await TouchTargetHelper.AssertAllTargetsMeetMinimumAsync(page);
    }

    [Theory]
    [InlineData("/dashboard")]
    [InlineData("/admin/crm")]
    [InlineData("/admin/schedule/new")]
    public async Task AuthenticatedPage_AllInteractiveElements_Meet44pxTouchTarget(string path)
    {
        var email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
        var password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        await using var context = await _pw.WebKit.NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.IPhone15));
        var page = await context.NewPageAsync();

        await SignInAsync(page, email, password);
        await page.GotoAsync($"{_pw.BaseUrl}{path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await TouchTargetHelper.AssertAllTargetsMeetMinimumAsync(page);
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
