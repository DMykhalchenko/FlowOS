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
        Theme theme = Theme.Light,
        Action<BrowserNewContextOptions>? configure = null,
        (string Email, string Password)? credentials = null)
    {
        // `configure` adjusts the profile's options (a viewport or a scale the profiles do not name — the help-centre capture takes 390 and 1440 px in one engine);
        // `credentials` signs in as another person than the suite's default (the help capture photographs a student's flow as a student).
        var (email, password) = credentials ?? E2ECredentials.RequireOrSkip();

        var statePath = await GetOrCreateStorageStateAsync(fixture, profile, email, password);

        var opts = BrowserProfiles.ForProfile(profile, theme);
        configure?.Invoke(opts);
        opts.StorageStatePath = statePath;

        return await fixture.BrowserFor(profile).NewContextAsync(opts);
    }

    /// <summary>
    /// A context signed in as a stand account through the stand's signed door (FlowOS#11048, D9): no password, the session cookie is minted for the e-mail the ops <c>state</c> verb named.
    /// </summary>
    public static async Task<IBrowserContext> NewStandSessionContextAsync(
        PlaywrightFixture fixture,
        BrowserProfile profile,
        string email,
        Theme theme = Theme.Light,
        Action<BrowserNewContextOptions>? configure = null,
        System.Net.Cookie? sessionCookie = null)
    {
        // A caller that opens several contexts for one account mints the session once and passes it: every mint is a request to the stand's edge, and a burst of them is answered with a redirect.
        var cookie = sessionCookie ?? await Help.StandStates.SessionCookieAsync(fixture.BaseUrl, email);

        var opts = BrowserProfiles.ForProfile(profile, theme);
        configure?.Invoke(opts);

        var context = await fixture.BrowserFor(profile).NewContextAsync(opts);
        await context.AddCookiesAsync([new Microsoft.Playwright.Cookie
        {
            Name = cookie.Name,
            Value = cookie.Value,
            Domain = cookie.Domain,
            Path = "/",
            HttpOnly = true,
            Secure = fixture.BaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase),
        }]);

        // A staging stand sits behind Cloudflare Access: its service token goes on the requests to the stand's own host only (a route, not a context-wide header, so no third party sees it).
        if (Help.StandStates.AccessHeaders(fixture.BaseUrl) is { } access)
        {
            await context.RouteAsync($"{fixture.BaseUrl.TrimEnd('/')}/**", route =>
                route.ContinueAsync(new() { Headers = route.Request.Headers.Concat(access).GroupBy(h => h.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last().Value) }));
        }

        return context;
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

            // `?method=email` opens the email sheet directly (SignInPage `Method == "email"`). Clicking the email way of `.auth-ways` failed on
            // every phone profile: there the door opens on the choice screen (board Welcome), where `.auth-ways` is hidden (#11452).
            await page.GotoAsync($"{fixture.BaseUrl}/account/sign-in?method=email");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await DismissCookieConsentAsync(page);

            // Selectors track the current sign-in surface: the email form `#af-email` sits inside the auth sheet and is submitted by Enter in the password field
            // (the nav-dock confirm key it used to need is not drawn on the door any more — the stale selector is how this helper stopped being able to sign anyone in, #5281).
            await page.FillAsync(".auth-sheet #af-email input[name=Email]", email);
            await page.FillAsync(".auth-sheet #af-email input[name=Password]", password);
            await page.PressAsync(".auth-sheet #af-email input[name=Password]", "Enter");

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
