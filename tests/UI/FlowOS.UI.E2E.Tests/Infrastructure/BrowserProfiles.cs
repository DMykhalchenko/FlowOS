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
}
