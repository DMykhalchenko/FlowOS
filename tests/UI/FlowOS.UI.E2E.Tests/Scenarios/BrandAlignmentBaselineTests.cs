namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// Visual regression baselines for pages that have brand-alignment gaps against the
/// canonical brand-assets/pages/* mockups. These baselines capture the *current* (pre-fix)
/// state so that each implementation issue (#1704–#1713) can verify its visual delta.
///
/// Pages covered (4) × 5 profiles × 2 themes = 40 baselines.
/// Related issues: #1705 (crm-detail), #1706 (settings), #1707 (profile), #1711 (calendar)
///
/// To capture initial baselines: FLOWOS_E2E_UPDATE_SNAPSHOTS=1 dotnet test --filter RequiresE2E
/// Requires: FLOWOS_E2E_EMAIL, FLOWOS_E2E_PASSWORD, FLOWOS_E2E_BASE_URL
/// CRM test also requires FLOWOS_E2E_DB_CONNECTION_STRING (skips gracefully when absent)
/// </summary>
[Trait("Category", "RequiresE2E")]
public sealed class BrandAlignmentBaselineTests : IClassFixture<PlaywrightFixture>, IClassFixture<E2ESeedFixture>
{
    private readonly PlaywrightFixture _pw;
    private readonly E2ESeedFixture _seed;
    private static readonly string? Email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
    private static readonly string? Password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");

    public BrandAlignmentBaselineTests(PlaywrightFixture pw, E2ESeedFixture seed)
    {
        _pw = pw;
        _seed = seed;
    }

    // /calendar — calendar home; baseline for #1711 (day→mini-menu drill-in gap)
    // Canonical reference: brand-assets/pages/15-calendar.html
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
    public async Task CalendarHome_MatchesBaseline(BrowserProfile profile, Theme theme)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password, theme);
        if (context is null) return;
        await using var _ = context;

        await TraceHelper.RunAsync(context, "brand-calendar-home", profile, async () =>
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync($"{_pw.BaseUrl}/calendar");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await VisualRegressionHelper.AssertMatchesBaselineAsync(page, "brand-calendar-home", profile, theme);
        });
    }

    // /me/settings — account settings surface; baseline for #1706 (navigation-toward rows gap)
    // Canonical reference: brand-assets/pages/settings.html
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
    public async Task AccountSettings_MatchesBaseline(BrowserProfile profile, Theme theme)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password, theme);
        if (context is null) return;
        await using var _ = context;

        await TraceHelper.RunAsync(context, "brand-account-settings", profile, async () =>
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync($"{_pw.BaseUrl}/me/settings");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await VisualRegressionHelper.AssertMatchesBaselineAsync(page, "brand-account-settings", profile, theme);
        });
    }

    // /practitioner/profile — profile edit/social surface; baseline for #1707 (social view gap)
    // Canonical reference: brand-assets/pages/profile.html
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
    public async Task PractitionerProfile_MatchesBaseline(BrowserProfile profile, Theme theme)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password, theme);
        if (context is null) return;
        await using var _ = context;

        await TraceHelper.RunAsync(context, "brand-practitioner-profile", profile, async () =>
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync($"{_pw.BaseUrl}/practitioner/profile");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await VisualRegressionHelper.AssertMatchesBaselineAsync(page, "brand-practitioner-profile", profile, theme);
        });
    }

    // /admin/crm/{id} — CRM client detail page; baseline for #1705 (stat strip + 3-stat alignment)
    // Canonical reference: brand-assets/pages/crm-client.html
    // Requires FLOWOS_E2E_DB_CONNECTION_STRING — skips gracefully when absent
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
    public async Task CrmClientDetail_MatchesBaseline(BrowserProfile profile, Theme theme)
    {
        if (!_seed.Data.IsAvailable || _seed.Data.Clients.Count == 0) return;

        var clientId = _seed.Data.Clients[0].Id;

        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password, theme);
        if (context is null) return;
        await using var _ = context;

        await TraceHelper.RunAsync(context, "brand-crm-client-detail", profile, async () =>
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync($"{_pw.BaseUrl}/admin/crm/{clientId}");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await VisualRegressionHelper.AssertMatchesBaselineAsync(page, "brand-crm-client-detail", profile, theme);
        });
    }
}
