namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class SignInTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public SignInTests(PlaywrightFixture pw) => _pw = pw;

    [SkippableTheory]
    [InlineData(BrowserProfile.Desktop)]
    [InlineData(BrowserProfile.IPhone15)]
    public async Task SignInPage_Renders_AndShowsEmailForm(BrowserProfile profile)
    {
        await using var context = await _pw.BrowserFor(profile).NewContextAsync(BrowserProfiles.ForProfile(profile));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/account/sign-in");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await Expect(page.Locator("#af input[name=Email]")).ToBeVisibleAsync();
        await Expect(page.Locator("#af input[name=Password]")).ToBeVisibleAsync();
        await Expect(page.Locator("button.adk-confirm[form=af]")).ToBeVisibleAsync();
    }

    [SkippableTheory]
    [InlineData(BrowserProfile.Desktop)]
    [InlineData(BrowserProfile.IPhone15)]
    public async Task SignIn_WithValidCredentials_RedirectsAwayFromSignIn(BrowserProfile profile)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(_pw, profile);

        var page = await context.NewPageAsync();

        // A freshly created page sits on about:blank, which contains no URL at all — asserting
        // on it passed for every session, signed in or not. Navigate to a gated page first:
        // the redirect only stays away from sign-in if the stored session is genuinely valid.
        await page.GotoAsync($"{_pw.BaseUrl}/me/feed");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        Assert.DoesNotContain("/account/sign-in", page.Url);
    }
}
