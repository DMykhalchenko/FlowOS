namespace FlowOS.UI.E2E.Tests.Infrastructure;

/// <summary>
/// Launches the browsers the E2E scenarios drive.
///
/// A browser that cannot launch on this host (missing engine download, missing system
/// libraries) is recorded rather than thrown: throwing from <see cref="InitializeAsync"/>
/// fails the whole class at fixture level, so one unavailable engine took down every test
/// in the suite — including the ones that only ever needed the other engine (#3390).
/// The failure surfaces instead at the accessor, as a SKIP naming the engine and the reason,
/// so the tests that can run still run and the ones that cannot are visibly not covered.
/// </summary>
public sealed class PlaywrightFixture : IAsyncLifetime
{
    private IBrowser? _chromium;
    private IBrowser? _webKit;
    private string? _chromiumError;
    private string? _webKitError;

    public IPlaywright Playwright { get; private set; } = null!;

    public IBrowser Chromium => Require(_chromium, _chromiumError, nameof(Chromium));

    public IBrowser WebKit => Require(_webKit, _webKitError, nameof(WebKit));

    public string BaseUrl { get; } =
        Environment.GetEnvironmentVariable("FLOWOS_E2E_BASE_URL") ?? "http://localhost:5000";

    public async Task InitializeAsync()
    {
        Playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        (_chromium, _chromiumError) = await TryLaunchAsync(Playwright.Chromium);
        (_webKit, _webKitError) = await TryLaunchAsync(Playwright.Webkit);
    }

    // #11452 — every runner run ended «Test Run Aborted»: all 199 tests had reported, then the host sat idle until blame-hang
    // killed it 5 minutes later, with xUnit still waiting for the assembly to finish. A browser close that never answers is the
    // one unbounded wait here, so each close gets a deadline and says on stderr which engine did not answer; Playwright.Dispose
    // then ends the driver process, which takes any browser still open with it.
    private static readonly TimeSpan CloseDeadline = TimeSpan.FromSeconds(30);

    public async Task DisposeAsync()
    {
        await CloseWithinAsync(_chromium, nameof(Chromium));
        await CloseWithinAsync(_webKit, nameof(WebKit));
        Playwright?.Dispose();
    }

    private static async Task CloseWithinAsync(IBrowser? browser, string name)
    {
        if (browser is null)
            return;

        try
        {
            await browser.CloseAsync().WaitAsync(CloseDeadline);
        }
        catch (TimeoutException)
        {
            await Console.Error.WriteLineAsync($"[e2e] {name} did not close within {CloseDeadline.TotalSeconds:0} s; the driver is disposed instead (#11452).");
        }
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

    private static async Task<(IBrowser? Browser, string? Error)> TryLaunchAsync(IBrowserType type)
    {
        try
        {
            // FLOWOS_E2E_CHROMIUM_PATH: a Chromium the host already has, for a host where the bundled one cannot launch (CLAUDE.md → UI Development). Chromium only; WebKit has no such escape.
            var executable = type.Name == "chromium" ? Environment.GetEnvironmentVariable("FLOWOS_E2E_CHROMIUM_PATH") : null;
            return (await type.LaunchAsync(new() { Headless = true, ExecutablePath = string.IsNullOrWhiteSpace(executable) ? null : executable }), null);
        }
        catch (PlaywrightException ex)
        {
            return (null, ex.Message);
        }
    }

    private static IBrowser Require(IBrowser? browser, string? error, string name)
    {
        Skip.If(
            browser is null,
            $"{name} could not be launched on this host — this test cannot run. {error}");

        return browser!;
    }
}
