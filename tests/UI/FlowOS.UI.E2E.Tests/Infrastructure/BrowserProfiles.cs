namespace FlowOS.UI.E2E.Tests.Infrastructure;

public enum BrowserProfile { Desktop, IPhone15 }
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
            BrowserProfile.IPhone15 => new BrowserNewContextOptions
            {
                ViewportSize = new() { Width = 390, Height = 844 },
                DeviceScaleFactor = 3,
                IsMobile = true,
                HasTouch = true,
                ColorScheme = colorScheme,
                UserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1",
            },
            _ => throw new ArgumentOutOfRangeException(nameof(profile)),
        };
    }
}
