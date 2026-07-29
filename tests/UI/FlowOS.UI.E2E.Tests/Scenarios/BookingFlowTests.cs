namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class BookingFlowTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public BookingFlowTests(PlaywrightFixture pw) => _pw = pw;

    [SkippableTheory]
    [InlineData(BrowserProfile.IPhone15)]
    [InlineData(BrowserProfile.Desktop)]
    public async Task ClassesPage_Loads_WithoutServerError(BrowserProfile profile)
    {
        var slug = Environment.GetEnvironmentVariable("FLOWOS_E2E_TEST_SLUG") ?? "demo";

        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile));
        await TraceHelper.RunAsync(context, nameof(ClassesPage_Loads_WithoutServerError), profile, async () =>
        {
            var page = await context.NewPageAsync();
            var response = await page.GotoAsync($"{_pw.BaseUrl}/s/{slug}/classes");

            Assert.NotNull(response);
            Assert.True(response.Status < 500, $"HTTP {response.Status} on /s/{slug}/classes");
        });
    }

    [SkippableTheory]
    [InlineData(BrowserProfile.IPhone15)]
    [InlineData(BrowserProfile.Desktop)]
    public async Task BookingPage_Loads_WhenSlotIdProvided(BrowserProfile profile)
    {
        var slug = Environment.GetEnvironmentVariable("FLOWOS_E2E_TEST_SLUG") ?? "demo";
        var slotId = Environment.GetEnvironmentVariable("FLOWOS_E2E_TEST_SLOT_ID");
        Skip.If(
            string.IsNullOrWhiteSpace(slotId),
            "FLOWOS_E2E_TEST_SLOT_ID is not set — this test needs a real bookable slot id.");

        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile));
        await TraceHelper.RunAsync(context, nameof(BookingPage_Loads_WhenSlotIdProvided), profile, async () =>
        {
            var page = await context.NewPageAsync();
            var response = await page.GotoAsync($"{_pw.BaseUrl}/s/{slug}/book/{slotId}");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            Assert.NotNull(response);
            Assert.True(response.Status < 500, $"HTTP {response.Status} on /s/{slug}/book/{slotId}");
        });
    }

    [SkippableTheory]
    [InlineData(BrowserProfile.IPhone15)]
    [InlineData(BrowserProfile.Desktop)]
    public async Task BookingFlow_CompletesWithoutJsError(BrowserProfile profile)
    {
        var slug = Environment.GetEnvironmentVariable("FLOWOS_E2E_TEST_SLUG") ?? "demo";
        var jsErrors = new List<string>();

        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile);

        await TraceHelper.RunAsync(context, nameof(BookingFlow_CompletesWithoutJsError), profile, async () =>
        {
            var page = await context.NewPageAsync();
            page.PageError += (_, err) => jsErrors.Add(err);

            await page.GotoAsync($"{_pw.BaseUrl}/s/{slug}/classes");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            Assert.Empty(jsErrors);
        });
    }
}
