namespace FlowOS.UI.E2E.Tests.Infrastructure;

/// <summary>
/// Manages authenticated browser contexts for E2E tests.
/// Sign-in is performed once per (email × profile) combination and the resulting
/// storage state (cookies + localStorage) is reused across tests to avoid redundant
/// login round-trips.
/// </summary>
public static class AuthHelper
{
    private static readonly SemaphoreSlim _lock = new(1, 1);
    private static readonly Dictionary<string, string> _stateCache = new();

    /// <summary>
    /// Returns an authenticated <see cref="IBrowserContext"/> for the given profile.
    /// Creates and caches a storage-state file on the first call for a given email.
    /// SKIPS the calling test when credentials are absent — the caller must therefore be a
    /// <c>[SkippableFact]</c> / <c>[SkippableTheory]</c>. It never returns null: the previous
    /// null-on-missing-credentials contract turned every call site into `if (context is null)
    /// return;`, which xUnit reports as a PASS (#3390).
    /// </summary>
    public static async Task<IBrowserContext> NewAuthenticatedContextAsync(
        PlaywrightFixture fixture,
        BrowserProfile profile,
        Theme theme = Theme.Light)
    {
        var (email, password) = E2ECredentials.RequireOrSkip();

        var statePath = await GetOrCreateStorageStateAsync(fixture, profile, email, password);

        var opts = BrowserProfiles.ForProfile(profile, theme);
        opts.StorageStatePath = statePath;

        return await fixture.BrowserFor(profile).NewContextAsync(opts);
    }

    private static async Task<string> GetOrCreateStorageStateAsync(
        PlaywrightFixture fixture,
        BrowserProfile profile,
        string email,
        string password)
    {
        // Key by email only — storage state is browser-agnostic (cookies + localStorage).
        var cacheKey = email.ToLowerInvariant();

        await _lock.WaitAsync();
        try
        {
            if (_stateCache.TryGetValue(cacheKey, out var cached) && File.Exists(cached))
                return cached;

            var opts = BrowserProfiles.ForProfile(profile);
            await using var context = await fixture.BrowserFor(profile).NewContextAsync(opts);
            var page = await context.NewPageAsync();

            await page.GotoAsync($"{fixture.BaseUrl}/account/sign-in");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await DismissCookieConsentAsync(page);

            // Selectors track the current sign-in surface (SignInPage.razor): the auth form is
            // `#af`, submitted by the nav-dock confirm key, which lives OUTSIDE the form and is
            // bound to it by `form="af"`. A bare `button[type=submit]` matches three dock keys and
            // fails Playwright strict mode — which is how this helper could never sign anyone in.
            await page.FillAsync("#af input[name=Email]", email);
            await page.FillAsync("#af input[name=Password]", password);
            await page.Locator("button.adk-confirm[form=af]").ClickAsync();

            await page.WaitForURLAsync(
                url => !url.Contains("/account/sign-in"),
                new() { Timeout = 15_000 });

            var path = Path.Combine(
                Path.GetTempPath(),
                $"flowos-e2e-auth-{cacheKey.GetHashCode():x8}.json");

            await context.StorageStateAsync(new() { Path = path });
            _stateCache[cacheKey] = path;
            return path;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Accepts the cookie-consent banner if it is showing. On a fresh browser context the banner
    /// overlays the auth dock and intercepts pointer events on the confirm key, so sign-in times
    /// out before it is ever attempted — every authenticated scenario is unreachable until this
    /// runs. A real user dismisses it the same way; nothing here bypasses the consent gate.
    /// </summary>
    private static async Task DismissCookieConsentAsync(IPage page)
    {
        var acceptAll = page.Locator("[data-cookie-consent] [data-cc-accept-all]");
        if (await acceptAll.CountAsync() == 0 || !await acceptAll.First.IsVisibleAsync())
            return;

        await acceptAll.First.ClickAsync();
        await page.Locator("[data-cookie-consent]").WaitForAsync(
            new() { State = WaitForSelectorState.Hidden, Timeout = 5_000 });
    }

    /// <summary>Clears all cached storage-state files. Call between test runs if needed.</summary>
    public static void ClearCache()
    {
        foreach (var path in _stateCache.Values.Where(File.Exists))
            File.Delete(path);
        _stateCache.Clear();
    }
}
