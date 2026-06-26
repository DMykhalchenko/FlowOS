namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// Visual regression baselines for authenticated pages that need consistent data to produce
/// stable screenshots. <see cref="E2ESeedFixture"/> inserts deterministic Bogus data
/// (seed 1337) before each test class and removes it after — so baselines reflect a
/// predictable UI state regardless of what else lives in the running app.
///
/// Pages covered (4) × 5 profiles × 2 themes = 40 baselines.
///
/// To capture initial baselines: FLOWOS_E2E_UPDATE_SNAPSHOTS=1 dotnet test --filter RequiresE2E
/// Requires: FLOWOS_E2E_EMAIL, FLOWOS_E2E_PASSWORD, FLOWOS_E2E_BASE_URL (+ optionally
///           FLOWOS_E2E_DB_CONNECTION_STRING for seeded data).
/// </summary>
[Trait("Category", "RequiresE2E")]
public sealed class SeededPageBaselineTests
    : IClassFixture<PlaywrightFixture>, IClassFixture<E2ESeedFixture>
{
    private readonly PlaywrightFixture _pw;
    private readonly E2ESeedFixture _seed;
    private static readonly string? Email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
    private static readonly string? Password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");

    public SeededPageBaselineTests(PlaywrightFixture pw, E2ESeedFixture seed)
    {
        _pw = pw;
        _seed = seed;
    }

    // /admin/crm — client list with seeded CRM data
    [Theory]
    [InlineData(BrowserProfile.Desktop, Theme.Light)]
    [InlineData(BrowserProfile.Desktop, Theme.Dark)]
    [InlineData(BrowserProfile.DesktopWide, Theme.Light)]
    [InlineData(BrowserProfile.DesktopWide, Theme.Dark)]
    [InlineData(BrowserProfile.IPhone11, Theme.Light)]
    [InlineData(BrowserProfile.IPhone11, Theme.Dark)]
    [InlineData(BrowserProfile.IPhone15, Theme.Light)]
    [InlineData(BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData(BrowserProfile.IPad, Theme.Light)]
    [InlineData(BrowserProfile.IPad, Theme.Dark)]
    public async Task CrmClientList_MatchesBaseline(BrowserProfile profile, Theme theme)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password, theme);
        if (context is null) return;
        await using var _ = context;

        await TraceHelper.RunAsync(context, "seeded-crm-client-list", profile, async () =>
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync($"{_pw.BaseUrl}/admin/crm");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await VisualRegressionHelper.AssertMatchesBaselineAsync(page, "seeded-crm-client-list", profile, theme);
        });
    }

    // /admin/schedule — schedule list with seeded slots
    [Theory]
    [InlineData(BrowserProfile.Desktop, Theme.Light)]
    [InlineData(BrowserProfile.Desktop, Theme.Dark)]
    [InlineData(BrowserProfile.DesktopWide, Theme.Light)]
    [InlineData(BrowserProfile.DesktopWide, Theme.Dark)]
    [InlineData(BrowserProfile.IPhone11, Theme.Light)]
    [InlineData(BrowserProfile.IPhone11, Theme.Dark)]
    [InlineData(BrowserProfile.IPhone15, Theme.Light)]
    [InlineData(BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData(BrowserProfile.IPad, Theme.Light)]
    [InlineData(BrowserProfile.IPad, Theme.Dark)]
    public async Task AdminScheduleList_MatchesBaseline(BrowserProfile profile, Theme theme)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password, theme);
        if (context is null) return;
        await using var _ = context;

        await TraceHelper.RunAsync(context, "seeded-admin-schedule", profile, async () =>
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync($"{_pw.BaseUrl}/admin/schedule");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await VisualRegressionHelper.AssertMatchesBaselineAsync(page, "seeded-admin-schedule", profile, theme);
        });
    }

    // /practitioner/calendar — host calendar with seeded slots
    [Theory]
    [InlineData(BrowserProfile.Desktop, Theme.Light)]
    [InlineData(BrowserProfile.Desktop, Theme.Dark)]
    [InlineData(BrowserProfile.DesktopWide, Theme.Light)]
    [InlineData(BrowserProfile.DesktopWide, Theme.Dark)]
    [InlineData(BrowserProfile.IPhone11, Theme.Light)]
    [InlineData(BrowserProfile.IPhone11, Theme.Dark)]
    [InlineData(BrowserProfile.IPhone15, Theme.Light)]
    [InlineData(BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData(BrowserProfile.IPad, Theme.Light)]
    [InlineData(BrowserProfile.IPad, Theme.Dark)]
    public async Task PractitionerCalendar_MatchesBaseline(BrowserProfile profile, Theme theme)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password, theme);
        if (context is null) return;
        await using var _ = context;

        await TraceHelper.RunAsync(context, "seeded-practitioner-calendar", profile, async () =>
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync($"{_pw.BaseUrl}/practitioner/calendar");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await VisualRegressionHelper.AssertMatchesBaselineAsync(page, "seeded-practitioner-calendar", profile, theme);
        });
    }

    // /practitioner/venues — practitioner spaces page
    [Theory]
    [InlineData(BrowserProfile.Desktop, Theme.Light)]
    [InlineData(BrowserProfile.Desktop, Theme.Dark)]
    [InlineData(BrowserProfile.DesktopWide, Theme.Light)]
    [InlineData(BrowserProfile.DesktopWide, Theme.Dark)]
    [InlineData(BrowserProfile.IPhone11, Theme.Light)]
    [InlineData(BrowserProfile.IPhone11, Theme.Dark)]
    [InlineData(BrowserProfile.IPhone15, Theme.Light)]
    [InlineData(BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData(BrowserProfile.IPad, Theme.Light)]
    [InlineData(BrowserProfile.IPad, Theme.Dark)]
    public async Task PractitionerVenues_MatchesBaseline(BrowserProfile profile, Theme theme)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password, theme);
        if (context is null) return;
        await using var _ = context;

        await TraceHelper.RunAsync(context, "seeded-practitioner-venues", profile, async () =>
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync($"{_pw.BaseUrl}/practitioner/venues");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await VisualRegressionHelper.AssertMatchesBaselineAsync(page, "seeded-practitioner-venues", profile, theme);
        });
    }

    // /me/feed — student activity feed
    [Theory]
    [InlineData(BrowserProfile.Desktop, Theme.Light)]
    [InlineData(BrowserProfile.Desktop, Theme.Dark)]
    [InlineData(BrowserProfile.DesktopWide, Theme.Light)]
    [InlineData(BrowserProfile.DesktopWide, Theme.Dark)]
    [InlineData(BrowserProfile.IPhone11, Theme.Light)]
    [InlineData(BrowserProfile.IPhone11, Theme.Dark)]
    [InlineData(BrowserProfile.IPhone15, Theme.Light)]
    [InlineData(BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData(BrowserProfile.IPad, Theme.Light)]
    [InlineData(BrowserProfile.IPad, Theme.Dark)]
    public async Task StudentFeed_MatchesBaseline(BrowserProfile profile, Theme theme)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password, theme);
        if (context is null) return;
        await using var _ = context;

        await TraceHelper.RunAsync(context, "seeded-me-feed", profile, async () =>
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync($"{_pw.BaseUrl}/me/feed");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await VisualRegressionHelper.AssertMatchesBaselineAsync(page, "seeded-me-feed", profile, theme);
        });
    }
}
