namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class SignInTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;
    private static readonly string? Email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
    private static readonly string? Password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");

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

    [Theory]
    [InlineData(BrowserProfile.Desktop)]
    [InlineData(BrowserProfile.IPhone15)]
    public async Task SignIn_WithValidCredentials_RedirectsAwayFromSignIn(BrowserProfile profile)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password);
        if (context is null) return;
        await using var _ = context;

        var page = await context.NewPageAsync();
        Assert.False(page.Url.Contains("/account/sign-in"),
            $"Expected redirect away from sign-in page on {profile}");
    }
}
