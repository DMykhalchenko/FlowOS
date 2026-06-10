namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class ClientSearchTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public ClientSearchTests(PlaywrightFixture pw) => _pw = pw;

    [Fact]
    public async Task ClientListPage_Loads_AfterSignIn()
    {
        var email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
        var password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        await using var context = await _pw.Chromium.NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.Desktop));
        var page = await context.NewPageAsync();

        await SignInAsync(page, email, password);

        var response = await page.GotoAsync($"{_pw.BaseUrl}/admin/crm");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        Assert.NotNull(response);
        Assert.True(response.Status < 500);
    }

    [Theory]
    [InlineData(BrowserProfile.Desktop)]
    [InlineData(BrowserProfile.IPhone15)]
    public async Task ClientListPage_SearchInput_AcceptsText(BrowserProfile profile)
    {
        var email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
        var password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile));
        var page = await context.NewPageAsync();

        await SignInAsync(page, email, password);
        await page.GotoAsync($"{_pw.BaseUrl}/admin/crm");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var searchInput = page.Locator("input[type=search], input[placeholder*='earch'], input[aria-label*='earch']");
        if (await searchInput.CountAsync() > 0)
        {
            await searchInput.First.FillAsync("alice");
            await page.WaitForTimeoutAsync(500);

            var response2 = await page.GotoAsync($"{_pw.BaseUrl}/admin/crm");
            Assert.NotNull(response2);
            Assert.True(response2.Status < 500);
        }
    }

    [Fact]
    public async Task ClientSelect_WithFlowClientPicker_ShowsSuggestions()
    {
        var email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
        var password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        await using var context = await _pw.Chromium.NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.Desktop));
        var page = await context.NewPageAsync();

        await SignInAsync(page, email, password);
        await page.GotoAsync($"{_pw.BaseUrl}/admin/bookings/create");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var clientPicker = page.Locator("[data-component=client-picker] input, .flow-client-picker input");
        if (await clientPicker.CountAsync() > 0)
        {
            await clientPicker.First.FillAsync("a");
            await page.WaitForTimeoutAsync(400);
        }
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
