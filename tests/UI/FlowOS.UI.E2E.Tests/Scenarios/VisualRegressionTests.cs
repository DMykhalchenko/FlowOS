namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// Pixel comparison of the public pages only: the landing page and sign-in, which every visitor meets and no seeded data changes (#13519).
/// Signed-in pages are reviewed against the boards. Baselines are captured on the runner: e2e.yml with <c>update_snapshots</c>.
/// </summary>
[Trait("Category", "RequiresE2E")]
public sealed class VisualRegressionTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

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
}
