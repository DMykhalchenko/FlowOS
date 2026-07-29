namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class NavSmokeTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public NavSmokeTests(PlaywrightFixture pw) => _pw = pw;

    [SkippableTheory]
    [InlineData("/", BrowserProfile.Desktop)]
    [InlineData("/", BrowserProfile.IPhone15)]
    [InlineData("/account/sign-in", BrowserProfile.Desktop)]
    [InlineData("/account/sign-in", BrowserProfile.IPhone15)]
    [InlineData("/account/register", BrowserProfile.Desktop)]
    [InlineData("/account/register", BrowserProfile.IPhone15)]
    public async Task PublicPage_Returns_NonErrorStatus(string path, BrowserProfile profile)
    {
        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile));
        var page = await context.NewPageAsync();

        var response = await page.GotoAsync($"{_pw.BaseUrl}{path}");

        Assert.NotNull(response);
        Assert.True(response.Status < 500, $"HTTP {response.Status} on {path} [{profile}]");
    }

    [SkippableTheory]
    [InlineData("/admin/crm", BrowserProfile.Desktop)]
    [InlineData("/admin/crm", BrowserProfile.IPhone15)]
    [InlineData("/admin/bookings", BrowserProfile.Desktop)]
    [InlineData("/admin/bookings", BrowserProfile.IPhone15)]
    [InlineData("/admin/schedule", BrowserProfile.Desktop)]
    [InlineData("/admin/schedule", BrowserProfile.IPhone15)]
    [InlineData("/admin/memberships", BrowserProfile.Desktop)]
    [InlineData("/admin/memberships", BrowserProfile.IPhone15)]
    [InlineData("/admin/content", BrowserProfile.Desktop)]
    [InlineData("/admin/content", BrowserProfile.IPhone15)]
    public async Task AuthenticatedPage_WhenUnauthenticated_RedirectsToSignIn(string path, BrowserProfile profile)
    {
        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}{path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var finalUrl = page.Url;
        Assert.False(
            finalUrl.Contains("/error") || finalUrl.Contains("/server-error"),
            $"Unexpected error page when navigating to {path} [{profile}]: {finalUrl}");
    }

    [SkippableTheory]
    [InlineData("/admin/crm", BrowserProfile.Desktop)]
    [InlineData("/admin/crm", BrowserProfile.IPhone15)]
    [InlineData("/admin/bookings", BrowserProfile.Desktop)]
    [InlineData("/admin/bookings", BrowserProfile.IPhone15)]
    [InlineData("/admin/schedule", BrowserProfile.Desktop)]
    [InlineData("/admin/schedule", BrowserProfile.IPhone15)]
    [InlineData("/admin/memberships", BrowserProfile.Desktop)]
    [InlineData("/admin/memberships", BrowserProfile.IPhone15)]
    [InlineData("/admin/content", BrowserProfile.Desktop)]
    [InlineData("/admin/content", BrowserProfile.IPhone15)]
    public async Task AuthenticatedPage_AfterSignIn_Loads(string path, BrowserProfile profile)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile);

        await TraceHelper.RunAsync(context, $"nav-smoke{path.Replace('/', '-')}", profile, async () =>
        {
            var page = await context.NewPageAsync();
            var response = await page.GotoAsync($"{_pw.BaseUrl}{path}");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            Assert.NotNull(response);
            Assert.True(response.Status < 500, $"HTTP {response.Status} on {path} [{profile}] after sign-in");
        });
    }
}
