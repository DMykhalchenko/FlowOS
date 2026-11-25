using Deque.AxeCore.Playwright;

namespace FlowOS.UI.E2E.Tests.Scenarios;

[Trait("Category", "RequiresE2E")]
public sealed class AccessibilityTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public AccessibilityTests(PlaywrightFixture pw) => _pw = pw;

    [SkippableTheory]
    [InlineData("/", Theme.Light)]
    [InlineData("/", Theme.Dark)]
    [InlineData("/account/sign-in", Theme.Light)]
    [InlineData("/account/sign-in", Theme.Dark)]
    [InlineData("/account/register", Theme.Light)]
    [InlineData("/account/register", Theme.Dark)]
    public async Task PublicPage_HasNo_WcagCriticalOrSeriousViolations(string path, Theme theme)
    {
        // #11476 — `/` brings its copy in with an entrance animation (.lp-reveal, 0.8s after up to 0.38s) and a scroll reveal
        // (.lp-scroll, opacity 0 → 1 over 0.7s), both only under prefers-reduced-motion: no-preference. axe measured
        // whatever frame it landed on, so the same commit reported 0 to 65 contrast nodes. Reduced motion draws the
        // settled colours at once: the contrast a reader gets once the text has arrived, which is what WCAG asks about.
        var options = BrowserProfiles.ForProfile(BrowserProfile.Desktop, theme);
        options.ReducedMotion = ReducedMotion.Reduce;
        await using var context = await _pw.Chromium.NewContextAsync(options);
        // #3438 — ColorScheme alone never reaches a public page's real dark theme (.lp-root reads an
        // explicit cookie/localStorage choice, not prefers-color-scheme); without this, every
        // "Theme.Dark" public-page case above photographed the light theme twice.
        await BrowserProfiles.ApplyPublicSurfaceThemeAsync(context, _pw.BaseUrl, theme);
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}{path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // .lp-b2-wheel (Home only) is a decorative, aria-hidden="true" 3D carousel of illustrative
        // event cards — the near/far tiers are intentionally blurred+faded to signal depth, not
        // meant to be read; the section's real content is the adjacent heading/copy (#3393).
        await AxeHelper.AssertNoWcagViolationsAsync(page, path == "/" ? [".lp-b2-wheel"] : []);
    }

    [SkippableTheory]
    [InlineData("/admin/crm", Theme.Light)]
    [InlineData("/admin/crm", Theme.Dark)]
    [InlineData("/admin/schedule/new", Theme.Light)]
    [InlineData("/admin/schedule/new", Theme.Dark)]
    public async Task AuthenticatedPage_HasNo_WcagCriticalOrSeriousViolations(string path, Theme theme)
    {
        await using var context = await AuthHelper.NewAuthenticatedContextAsync(
            _pw, BrowserProfile.Desktop, theme);
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}{path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await AxeHelper.AssertNoWcagViolationsAsync(page);
    }

}
