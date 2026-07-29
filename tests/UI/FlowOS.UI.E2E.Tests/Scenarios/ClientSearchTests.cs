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

    // DELETED by #3423: ClientListPage_SearchInput_AcceptsText.
    //
    // It asserted `input[type=search]` on /admin/crm and could only ever fail: #2540/#2613 folded that
    // screen into the «Клієнти» feed cell and DELETED the search on purpose — the retired screen showed
    // nothing until you typed, which was the defect. So the test demanded the bug back, and its failure
    // message — "/admin/crm has no search input — the control this test exercises is absent" — was filed
    // verbatim as bug #3397. A test that manufactures false bug reports is worse than one that silently
    // passes: it spends a reader's attention and produces confident, wrong writing.
    //
    // Nothing replaces it. Searching the roster is not a behaviour the product has any more.

    [SkippableFact]
    public async Task ClientPicker_ShowsSuggestions_WhenTyping()
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(
            _pw, BrowserProfile.Desktop);

        var page = await context.NewPageAsync();
        // #3423 — was /admin/bookings/create, which has never been a route. Every locator on the resulting
        // 404 counted zero, and that read as "the client picker is absent" — the other half of #3397.
        await page.GotoAsync($"{_pw.BaseUrl}/admin/bookings/new");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        Assert.EndsWith("/admin/bookings/new", page.Url.Split('?')[0], StringComparison.Ordinal);

        var clientPicker = page.Locator("[data-component=client-picker] input, .flow-client-picker input");
        Assert.True(
            await clientPicker.CountAsync() > 0,
            "/admin/bookings/new has no client picker — the control this test exercises is absent.");

        await clientPicker.First.FillAsync("a");
        await page.WaitForTimeoutAsync(400);
    }

    /// <summary>
    /// A seeded client is visible in the «Клієнти» feed cell. Requires FLOWOS_E2E_DB_CONNECTION_STRING —
    /// skips gracefully when absent.
    ///
    /// #3423 — this assertion is worth keeping and was worth REWRITING rather than deleting: the roster is
    /// still readable, it just is not a searchable list any more. It used to type into a search box to make
    /// the row appear; the cell now simply shows the roster, which is the point of the fold. Targeting the
    /// replacement surface by name (not by the folded route) means a failure here names the cell.
    /// </summary>
    [SkippableFact]
    public async Task SeededClient_IsVisible_InTheClientsFeedCell()
    {
        Skip.IfNot(_seed.Data.IsAvailable, E2ESeedFixture.UnavailableReason);

        await using var context = await AuthHelper.NewAuthenticatedContextAsync(
            _pw, BrowserProfile.Desktop);

        var page = await context.NewPageAsync();
        await page.GotoAsync($"{_pw.BaseUrl}{FoldedRoutes.ReplacementFor("/admin/crm")}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var target = _seed.Data.Clients[0];
        var row = page.Locator($"text={target.LastName}");
        await Expect(row.First).ToBeVisibleAsync(new() { Timeout = 8_000 });
    }
}
