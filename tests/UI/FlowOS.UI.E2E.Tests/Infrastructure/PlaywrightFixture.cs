namespace FlowOS.UI.E2E.Tests.Infrastructure;

public sealed class PlaywrightFixture : IAsyncLifetime
{
    public IPlaywright Playwright { get; private set; } = null!;
    public IBrowser Chromium { get; private set; } = null!;
    public IBrowser WebKit { get; private set; } = null!;

    public string BaseUrl { get; } =
        Environment.GetEnvironmentVariable("FLOWOS_E2E_BASE_URL") ?? "http://localhost:5000";

    public async Task InitializeAsync()
    {
        Playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        Chromium = await Playwright.Chromium.LaunchAsync(new() { Headless = true });
        WebKit = await Playwright.Webkit.LaunchAsync(new() { Headless = true });
    }

    public async Task DisposeAsync()
    {
        await Chromium.CloseAsync();
        await WebKit.CloseAsync();
        Playwright.Dispose();
    }

    public IBrowser BrowserFor(BrowserProfile profile) => profile switch
    {
        BrowserProfile.Desktop => Chromium,
        BrowserProfile.DesktopWide => Chromium,
        BrowserProfile.IPhone11 => WebKit,
        BrowserProfile.IPhone15 => WebKit,
        BrowserProfile.IPad => WebKit,
        _ => throw new ArgumentOutOfRangeException(nameof(profile)),
    };
}
