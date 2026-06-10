namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class BookingFlowTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public BookingFlowTests(PlaywrightFixture pw) => _pw = pw;

    [Theory]
    [InlineData(BrowserProfile.IPhone15)]
    [InlineData(BrowserProfile.Desktop)]
    public async Task ClassesPage_Loads_WithoutServerError(BrowserProfile profile)
    {
        var slug = Environment.GetEnvironmentVariable("FLOWOS_E2E_TEST_SLUG") ?? "demo";

        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile));
        var page = await context.NewPageAsync();

        var response = await page.GotoAsync($"{_pw.BaseUrl}/s/{slug}/classes");

        Assert.NotNull(response);
        Assert.True(response.Status < 500, $"HTTP {response.Status} on /s/{slug}/classes");
    }

    [Theory]
    [InlineData(BrowserProfile.IPhone15)]
    [InlineData(BrowserProfile.Desktop)]
    public async Task BookingPage_Loads_WhenSlotIdProvided(BrowserProfile profile)
    {
        var slug = Environment.GetEnvironmentVariable("FLOWOS_E2E_TEST_SLUG") ?? "demo";
        var slotId = Environment.GetEnvironmentVariable("FLOWOS_E2E_TEST_SLOT_ID");
        if (string.IsNullOrWhiteSpace(slotId))
            return;

        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile));
        var page = await context.NewPageAsync();

        var response = await page.GotoAsync($"{_pw.BaseUrl}/s/{slug}/book/{slotId}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        Assert.NotNull(response);
        Assert.True(response.Status < 500, $"HTTP {response.Status} on /s/{slug}/book/{slotId}");
    }

    [Fact]
    public async Task BookingFlow_Mobile_CompletesWithoutJsError()
    {
        var email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
        var password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");
        var slug = Environment.GetEnvironmentVariable("FLOWOS_E2E_TEST_SLUG") ?? "demo";
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        var jsErrors = new List<string>();
        await using var context = await _pw.WebKit.NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.IPhone15));
        var page = await context.NewPageAsync();
        page.PageError += (_, err) => jsErrors.Add(err);

        await SignInAsync(page, email, password);

        await page.GotoAsync($"{_pw.BaseUrl}/s/{slug}/classes");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        Assert.Empty(jsErrors);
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
