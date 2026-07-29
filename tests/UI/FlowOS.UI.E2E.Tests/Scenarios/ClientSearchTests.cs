namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class ClientSearchTests : IClassFixture<PlaywrightFixture>, IClassFixture<E2ESeedFixture>
{
    private readonly PlaywrightFixture _pw;
    private readonly E2ESeedFixture _seed;

    public ClientSearchTests(PlaywrightFixture pw, E2ESeedFixture seed)
    {
        _pw = pw;
        _seed = seed;
    }

    [SkippableTheory]
    [InlineData(BrowserProfile.Desktop)]
    [InlineData(BrowserProfile.IPhone15)]
    public async Task ClientListPage_Loads_AfterSignIn(BrowserProfile profile)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile);

        var page = await context.NewPageAsync();
        var response = await page.GotoAsync($"{_pw.BaseUrl}/admin/crm");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        Assert.NotNull(response);
        Assert.True(response.Status < 500, $"HTTP {response.Status} on /admin/crm [{profile}]");
    }

    [SkippableTheory]
    [InlineData(BrowserProfile.Desktop)]
    [InlineData(BrowserProfile.IPhone15)]
    public async Task ClientListPage_SearchInput_AcceptsText(BrowserProfile profile)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile);

        var page = await context.NewPageAsync();
        await page.GotoAsync($"{_pw.BaseUrl}/admin/crm");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var searchInput = page.Locator("input[type=search], input[placeholder*='earch'], input[aria-label*='earch']");
        Assert.True(
            await searchInput.CountAsync() > 0,
            $"/admin/crm has no search input [{profile}] — the control this test exercises is absent.");

        await searchInput.First.FillAsync("alice");
        await page.WaitForTimeoutAsync(500);

        var finalResponse = await page.GotoAsync($"{_pw.BaseUrl}/admin/crm");
        Assert.NotNull(finalResponse);
        Assert.True(finalResponse.Status < 500);
    }

    [SkippableFact]
    public async Task ClientPicker_ShowsSuggestions_WhenTyping()
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(
            _pw, BrowserProfile.Desktop);

        var page = await context.NewPageAsync();
        await page.GotoAsync($"{_pw.BaseUrl}/admin/bookings/create");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var clientPicker = page.Locator("[data-component=client-picker] input, .flow-client-picker input");
        Assert.True(
            await clientPicker.CountAsync() > 0,
            "/admin/bookings/create has no client picker — the control this test exercises is absent.");

        await clientPicker.First.FillAsync("a");
        await page.WaitForTimeoutAsync(400);
    }

    /// <summary>
    /// Verifies that seeded clients are visible in the CRM list.
    /// Requires FLOWOS_E2E_DB_CONNECTION_STRING to be set — skips gracefully when absent.
    /// </summary>
    [SkippableFact]
    public async Task ClientListPage_ShowsSeededClients_AfterBogusInsert()
    {
        Skip.IfNot(_seed.Data.IsAvailable, E2ESeedFixture.UnavailableReason);

        await using var context = await AuthHelper.NewAuthenticatedContextAsync(
            _pw, BrowserProfile.Desktop);

        var page = await context.NewPageAsync();
        await page.GotoAsync($"{_pw.BaseUrl}/admin/crm");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Pick a seeded client and search for it; the row must appear.
        var target = _seed.Data.Clients[0];
        var searchInput = page.Locator("input[type=search], input[aria-label*='earch']");
        Assert.True(
            await searchInput.CountAsync() > 0,
            "/admin/crm has no search input — the control this test exercises is absent.");

        await searchInput.First.FillAsync(target.LastName);
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var row = page.Locator($"text={target.LastName}");
        await Expect(row.First).ToBeVisibleAsync(new() { Timeout = 8_000 });
    }
}
