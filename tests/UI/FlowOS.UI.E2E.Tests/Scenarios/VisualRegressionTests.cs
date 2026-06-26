namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class VisualRegressionTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;
    private static readonly string? Email = Environment.GetEnvironmentVariable("FLOWOS_E2E_EMAIL");
    private static readonly string? Password = Environment.GetEnvironmentVariable("FLOWOS_E2E_PASSWORD");

    public VisualRegressionTests(PlaywrightFixture pw) => _pw = pw;

    // Public pages — 2 pages × 5 profiles × 2 themes = 20 baselines
    [Theory]
    [InlineData("/", "landing", BrowserProfile.Desktop, Theme.Light)]
    [InlineData("/", "landing", BrowserProfile.Desktop, Theme.Dark)]
    [InlineData("/", "landing", BrowserProfile.DesktopWide, Theme.Light)]
    [InlineData("/", "landing", BrowserProfile.DesktopWide, Theme.Dark)]
    [InlineData("/", "landing", BrowserProfile.IPhone11, Theme.Light)]
    [InlineData("/", "landing", BrowserProfile.IPhone11, Theme.Dark)]
    [InlineData("/", "landing", BrowserProfile.IPhone15, Theme.Light)]
    [InlineData("/", "landing", BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData("/", "landing", BrowserProfile.IPad, Theme.Light)]
    [InlineData("/", "landing", BrowserProfile.IPad, Theme.Dark)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.Desktop, Theme.Light)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.Desktop, Theme.Dark)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.DesktopWide, Theme.Light)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.DesktopWide, Theme.Dark)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.IPhone11, Theme.Light)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.IPhone11, Theme.Dark)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.IPhone15, Theme.Light)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.IPad, Theme.Light)]
    [InlineData("/account/sign-in", "signin", BrowserProfile.IPad, Theme.Dark)]
    public async Task PublicPage_MatchesBaseline(string path, string name, BrowserProfile profile, Theme theme)
    {
        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile, theme));
        await TraceHelper.RunAsync(context, name, profile, async () =>
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync($"{_pw.BaseUrl}{path}");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await VisualRegressionHelper.AssertMatchesBaselineAsync(page, name, profile, theme);
        });
    }

    // Authenticated pages — 3 pages × 5 profiles × 2 themes = 30 baselines
    [Theory]
    [InlineData("/admin/crm", "client-list", BrowserProfile.Desktop, Theme.Light)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.Desktop, Theme.Dark)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.DesktopWide, Theme.Light)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.DesktopWide, Theme.Dark)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.IPhone11, Theme.Light)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.IPhone11, Theme.Dark)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.IPhone15, Theme.Light)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.IPad, Theme.Light)]
    [InlineData("/admin/crm", "client-list", BrowserProfile.IPad, Theme.Dark)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.Desktop, Theme.Light)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.Desktop, Theme.Dark)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.DesktopWide, Theme.Light)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.DesktopWide, Theme.Dark)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.IPhone11, Theme.Light)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.IPhone11, Theme.Dark)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.IPhone15, Theme.Light)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.IPad, Theme.Light)]
    [InlineData("/admin/schedule/new", "create-slot", BrowserProfile.IPad, Theme.Dark)]
    [InlineData("/practitioner/calendar", "host-cal", BrowserProfile.Desktop, Theme.Light)]
    [InlineData("/practitioner/calendar", "host-cal", BrowserProfile.Desktop, Theme.Dark)]
    [InlineData("/practitioner/calendar", "host-cal", BrowserProfile.DesktopWide, Theme.Light)]
    [InlineData("/practitioner/calendar", "host-cal", BrowserProfile.DesktopWide, Theme.Dark)]
    [InlineData("/practitioner/calendar", "host-cal", BrowserProfile.IPhone11, Theme.Light)]
    [InlineData("/practitioner/calendar", "host-cal", BrowserProfile.IPhone11, Theme.Dark)]
    [InlineData("/practitioner/calendar", "host-cal", BrowserProfile.IPhone15, Theme.Light)]
    [InlineData("/practitioner/calendar", "host-cal", BrowserProfile.IPhone15, Theme.Dark)]
    [InlineData("/practitioner/calendar", "host-cal", BrowserProfile.IPad, Theme.Light)]
    [InlineData("/practitioner/calendar", "host-cal", BrowserProfile.IPad, Theme.Dark)]
    public async Task AuthenticatedPage_MatchesBaseline(string path, string name, BrowserProfile profile, Theme theme)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile, Email, Password, theme);
        if (context is null) return;
        await using var _ = context;

        await TraceHelper.RunAsync(context, name, profile, async () =>
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync($"{_pw.BaseUrl}{path}");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await VisualRegressionHelper.AssertMatchesBaselineAsync(page, name, profile, theme);
        });
    }
}
