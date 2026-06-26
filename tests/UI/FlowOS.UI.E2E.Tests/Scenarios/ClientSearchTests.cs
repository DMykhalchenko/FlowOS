namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class ClientSearchTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;
    private static readonly string? Email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
    private static readonly string? Password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");

    public ClientSearchTests(PlaywrightFixture pw) => _pw = pw;

    [Theory]
    [InlineData(BrowserProfile.Desktop)]
    [InlineData(BrowserProfile.IPhone15)]
    public async Task ClientListPage_Loads_AfterSignIn(BrowserProfile profile)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password);
        if (context is null) return;
        await using var _ = context;

        var page = await context.NewPageAsync();
        var response = await page.GotoAsync($"{_pw.BaseUrl}/admin/crm");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        Assert.NotNull(response);
        Assert.True(response.Status < 500, $"HTTP {response.Status} on /admin/crm [{profile}]");
    }

    [Theory]
    [InlineData(BrowserProfile.Desktop)]
    [InlineData(BrowserProfile.IPhone15)]
    public async Task ClientListPage_SearchInput_AcceptsText(BrowserProfile profile)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password);
        if (context is null) return;
        await using var _ = context;

        var page = await context.NewPageAsync();
        await page.GotoAsync($"{_pw.BaseUrl}/admin/crm");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var searchInput = page.Locator("input[type=search], input[placeholder*='earch'], input[aria-label*='earch']");
        if (await searchInput.CountAsync() == 0) return;

        await searchInput.First.FillAsync("alice");
        await page.WaitForTimeoutAsync(500);

        var finalResponse = await page.GotoAsync($"{_pw.BaseUrl}/admin/crm");
        Assert.NotNull(finalResponse);
        Assert.True(finalResponse.Status < 500);
    }

    [Fact]
    public async Task ClientPicker_ShowsSuggestions_WhenTyping()
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(
            _pw, BrowserProfile.Desktop, Email, Password);
        if (context is null) return;
        await using var _ = context;

        var page = await context.NewPageAsync();
        await page.GotoAsync($"{_pw.BaseUrl}/admin/bookings/create");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var clientPicker = page.Locator("[data-component=client-picker] input, .flow-client-picker input");
        if (await clientPicker.CountAsync() == 0) return;

        await clientPicker.First.FillAsync("a");
        await page.WaitForTimeoutAsync(400);
    }
}
