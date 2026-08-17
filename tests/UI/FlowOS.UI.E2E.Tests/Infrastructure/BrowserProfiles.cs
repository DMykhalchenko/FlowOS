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

    // #3438 — a public/anon surface used to paint its OWN [data-theme] on .lp-root/.account-shell,
    // flat light regardless of prefers-color-scheme, so a Theme.Dark context option was a no-op
    // there and a scan believed it had photographed dark while never leaving light. #4129 retired
    // that shadow — ColorScheme alone would reach public dark now — but this helper stays, and stays
    // the way to do it: it takes the SAME explicit-choice path a real visitor's toggle takes, which
    // pins the theme independently of the harness's media-query emulation rather than through it.
    // Both halves are still needed: the `flowos-theme` cookie is what ThemeCookie.Resolve reads for
    // the server's first paint, and localStorage is what theme.js reads on load — set only one and
    // the two halves of the page (pre-render vs. post-hydration) disagree.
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
