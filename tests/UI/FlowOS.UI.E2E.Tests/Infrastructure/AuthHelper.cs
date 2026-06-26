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
    /// Returns <c>null</c> when credentials are absent (test should skip gracefully).
    /// </summary>
    public static async Task<IBrowserContext?> NewAuthenticatedContextAsync(
        PlaywrightFixture fixture,
        BrowserProfile profile,
        string? email,
        string? password,
        Theme theme = Theme.Light)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return null;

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

            // Expand the email/password form (details/summary disclosure pattern).
            var disclosure = page.Locator("summary.auth-method");
            if (await disclosure.CountAsync() > 0)
                await disclosure.ClickAsync();

            await page.FillAsync("input[type=email], input[name=email]", email);
            await page.FillAsync("input[type=password], input[name=password]", password);
            await page.Locator("button[type=submit]").ClickAsync();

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

    /// <summary>Clears all cached storage-state files. Call between test runs if needed.</summary>
    public static void ClearCache()
    {
        foreach (var path in _stateCache.Values.Where(File.Exists))
            File.Delete(path);
        _stateCache.Clear();
    }
}
