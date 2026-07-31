namespace FlowOS.UI.E2E.Tests.Infrastructure;

public enum BrowserProfile
{
    /// <summary>Laptop — 1280×720, Chromium.</summary>
    Desktop,
    /// <summary>Laptop wide — 1440×900, Chromium.</summary>
    DesktopWide,
    /// <summary>iPhone 11 — 414×896 @2x, WebKit, Safari 16 UA.</summary>
    IPhone11,
    /// <summary>iPhone 14/15 — 390×844 @3x, WebKit, Safari 17 UA.</summary>
    IPhone15,
    /// <summary>iPad 9th gen — 768×1024 @2x, WebKit, iPad Safari UA.</summary>
    IPad,
}

public enum Theme { Light, Dark }

public static class BrowserProfiles
{
    public static BrowserNewContextOptions ForProfile(BrowserProfile profile, Theme theme = Theme.Light)
    {
        var colorScheme = theme == Theme.Dark ? ColorScheme.Dark : ColorScheme.Light;

        return profile switch
        {
            BrowserProfile.Desktop => new BrowserNewContextOptions
            {
                ViewportSize = new() { Width = 1280, Height = 720 },
                ColorScheme = colorScheme,
            },

            BrowserProfile.DesktopWide => new BrowserNewContextOptions
            {
                ViewportSize = new() { Width = 1440, Height = 900 },
                ColorScheme = colorScheme,
            },

            BrowserProfile.IPhone11 => new BrowserNewContextOptions
            {
                ViewportSize = new() { Width = 414, Height = 896 },
                DeviceScaleFactor = 2,
                IsMobile = true,
                HasTouch = true,
                ColorScheme = colorScheme,
                UserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 16_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/16.0 Mobile/15E148 Safari/604.1",
            },

            BrowserProfile.IPhone15 => new BrowserNewContextOptions
            {
                ViewportSize = new() { Width = 390, Height = 844 },
                DeviceScaleFactor = 3,
                IsMobile = true,
                HasTouch = true,
                ColorScheme = colorScheme,
                UserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1",
            },

            BrowserProfile.IPad => new BrowserNewContextOptions
            {
                ViewportSize = new() { Width = 768, Height = 1024 },
                DeviceScaleFactor = 2,
                IsMobile = false,
                HasTouch = true,
                ColorScheme = colorScheme,
                UserAgent = "Mozilla/5.0 (iPad; CPU OS 16_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/16.0 Mobile/15E148 Safari/604.1",
            },

            _ => throw new ArgumentOutOfRangeException(nameof(profile)),
        };
    }

    /// <summary>Returns true when the profile represents a phone-sized mobile viewport.</summary>
    public static bool IsPhone(BrowserProfile profile) =>
        profile is BrowserProfile.IPhone11 or BrowserProfile.IPhone15;

    // #3438 — a public/anon surface (LandingLayout.razor:11) paints its OWN [data-theme] on
    // .lp-root, defaulting to light regardless of prefers-color-scheme; ColorScheme (above) only
    // drives <html>'s theme via theme.js's matchMedia fallback, which an authenticated/app-shell
    // page reads but a public page never does. So a Theme.Dark context option is a no-op there — a
    // scan believes it photographed dark and it never left light. Reaching the real public dark
    // theme requires the SAME explicit-choice path a real visitor's toggle takes: the `flowos-theme`
    // cookie (read server-side by ThemeCookie.Resolve for the first paint) AND localStorage (read
    // client-side by theme.js's syncPublicSurfaces on hydration) — setting only one leaves the other
    // half of the page (pre-render vs. post-hydration) on the wrong theme.
    public static async Task ApplyPublicSurfaceThemeAsync(IBrowserContext context, string baseUrl, Theme theme)
    {
        if (theme != Theme.Dark) return;

        var uri = new Uri(baseUrl);
        await context.AddCookiesAsync(
        [
            new Cookie
            {
                Name = "flowos-theme",
                Value = "dark",
                Domain = uri.Host,
                Path = "/",
            },
        ]);
        await context.AddInitScriptAsync("localStorage.setItem('flowos-theme', 'dark');");
    }
}
