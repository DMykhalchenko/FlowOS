namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class TouchTargetTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public TouchTargetTests(PlaywrightFixture pw) => _pw = pw;

    [SkippableTheory]
    [InlineData("/")]
    [InlineData("/account/sign-in")]
    [InlineData("/account/register")]
    public async Task PublicPage_AllInteractiveElements_Meet44pxTouchTarget(string path)
    {
        await using var context = await _pw.WebKit.NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.IPhone15));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}{path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await TouchTargetHelper.AssertAllTargetsMeetMinimumAsync(page);
    }

    [SkippableTheory]
    [InlineData("/admin/crm")]
    [InlineData("/admin/schedule/new")]
    public async Task AuthenticatedPage_AllInteractiveElements_Meet44pxTouchTarget(string path)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(
            _pw, BrowserProfile.IPhone15);
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}{path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await TouchTargetHelper.AssertAllTargetsMeetMinimumAsync(page);
    }

}
