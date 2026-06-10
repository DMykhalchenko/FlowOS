namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class SignInTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public SignInTests(PlaywrightFixture pw) => _pw = pw;

    [Theory]
    [InlineData(BrowserProfile.Desktop)]
    [InlineData(BrowserProfile.IPhone15)]
    public async Task SignInPage_Renders_AndShowsEmailForm(BrowserProfile profile)
    {
        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/account/sign-in");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await Expect(page.Locator(".signin-title")).ToBeVisibleAsync();
        await Expect(page.Locator("summary.auth-method")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task SignIn_WithValidCredentials_RedirectsToDashboard()
    {
        var email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
        var password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        await using var context = await _pw.Chromium.NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.Desktop));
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
    }

    [Fact]
    public async Task SignIn_Mobile_WithValidCredentials_RedirectsToDashboard()
    {
        var email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
        var password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        await using var context = await _pw.WebKit.NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.IPhone15));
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
    }
}
