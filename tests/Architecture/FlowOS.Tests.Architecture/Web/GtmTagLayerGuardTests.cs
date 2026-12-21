namespace FlowOS.Tests.Architecture.Web;

// #2636 — guards the consent-gated GTM/GA4 tag layer's load-bearing invariants that a render can't see:
// GTM loads ONLY after analytics consent, the container id is config-driven (never hard-coded), and the
// conversion-event taxonomy is actually emitted at the three surfaces. Source-level assertions so a
// regression is caught without a browser (live GA4 DebugView is the human verification step).
public sealed class GtmTagLayerGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot, relative));

    [Fact]
    public void GtmLoader_DefaultsConsentDenied()
    {
        var js = Read("src/Web/FlowOS.Web/wwwroot/js/gtm-loader.js");
        // Consent Mode default must be denied before GTM/GA4 sees anything.
        Assert.Contains("analytics_storage: 'denied'", js);
        Assert.Contains("ad_storage: 'denied'", js);
    }

    [Fact]
    public void GtmLoader_LoadsGtmOnlyWhenAnalyticsGranted()
    {
        var js = Read("src/Web/FlowOS.Web/wwwroot/js/gtm-loader.js");
        // The single gate: GTM is injected only inside the analytics-granted branch.
        Assert.Contains("if (state.analytics) loadGtm();", js);
        // And it reacts to a live grant rather than only reading once at load.
        Assert.Contains("flowos:consent-changed", js);
    }

    [Fact]
    public void GtmLoader_ContainerIdIsNotHardCoded()
    {
        var js = Read("src/Web/FlowOS.Web/wwwroot/js/gtm-loader.js");
        // The id comes from the server-rendered meta (App.razor ← config), never a literal in the script.
        Assert.DoesNotContain("GTM-", js);
        Assert.Contains("meta[name=\"flowos-gtm-container\"]", js);
    }

    [Fact]
    public void AppRazor_RendersContainerFromConfig_AndLoadsLoaderAfterConsent()
    {
        var app = Read("src/Web/FlowOS.Web/Components/App.razor");
        Assert.Contains("Analytics:Gtm:ContainerId", app);
        Assert.Contains("flowos-gtm-container", app);
        Assert.Contains("js/gtm-loader.js", app);
        // consent.js must precede gtm-loader.js (the loader reads window.flowosConsent).
        Assert.True(app.IndexOf("js/consent.js", StringComparison.Ordinal)
            < app.IndexOf("js/gtm-loader.js", StringComparison.Ordinal),
            "gtm-loader.js must load after consent.js");
    }

    [Fact]
    public void GtmLoader_PutsRouteKindIntoTheDataLayerBeforeGtmLoads()
    {
        var js = Read("src/Web/FlowOS.Web/wwwroot/js/gtm-loader.js");
        Assert.Contains("meta[name=\"flowos-route-kind\"]", js);
        Assert.Contains("push({ route_kind: routeKind })", js);
        // Before loadGtm() injects gtm.js, so the container's first evaluation already sees it.
        Assert.True(js.IndexOf("route_kind: routeKind", StringComparison.Ordinal)
            < js.IndexOf("function loadGtm", StringComparison.Ordinal));
    }

    [Fact]
    public void AppRazor_RendersTheRouteKindBesideTheContainer()
    {
        var app = Read("src/Web/FlowOS.Web/Components/App.razor");
        Assert.Contains("flowos-route-kind", app);
        Assert.Contains("AnalyticsRoutes.KindOf", app);
    }

    [Fact]
    public void BaseConfig_HasEmptyContainerId_SoDevAndBaseNoOp()
    {
        var appsettings = Read("src/Web/FlowOS.Web/appsettings.json");
        Assert.Contains("\"ContainerId\": \"\"", appsettings);
    }

    [Theory]
    // The taxonomy is emitted at the three surfaces the task names.
    // DEC-331 (K2, #7607): the app events left the GTM layer — only the marketing conversions are emitted here.
    [InlineData("src/Web/FlowOS.Web.UI/Components/Pages/Public/ConversionFormPage.razor", "\"generate_lead\")")]
    [InlineData("src/Web/FlowOS.Web/Account/SignupCompleteEvent.cs", "fos_evt=signup_complete")]
    // #11954 — every door that creates an account appends the marker to its first screen, not only the phone door.
    [InlineData("src/Web/FlowOS.Web/Account/AccountEndpoints.cs", "SignupCompleteEvent.ForNewAccount(")]
    [InlineData("src/Web/FlowOS.Web/Telegram/TelegramSignInEndpoints.cs", "SignupCompleteEvent.ForNewAccount(")]
    [InlineData("src/Web/FlowOS.Web/Booking/PublicVenuelessGuestRegisterEndpoints.cs", "SignupCompleteEvent.ForNewAccount(")]
    public void ConversionEvent_IsEmittedAtSurface(string file, string marker)
    {
        Assert.Contains(marker, Read(file));
    }

    // DEC-331 (K2, #7607): view_storefront, begin_booking and complete_booking are not tag events on /s, /p, the booking, the shop or the classes —
    // the product funnel is counted by the server (EventRollup). The one app event that stays is workspace_tile_open, the owner's documented exception
    // (#6275, seo-analytics-attribution.md), reaching GA4 only as route_kind=app. generate_lead of /bring-flowos stays too (a marketing page).
    [Theory]
    [InlineData("view_storefront")]
    [InlineData("begin_booking")]
    [InlineData("complete_booking")]
    public void TheAppEvents_AreNotEmittedByAnySurface(string name)
    {
        var offenders = WebSources.Enumerate(Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web"), "*.razor", SearchOption.AllDirectories)
            .Select(f => (File: f, Text: File.ReadAllText(f)))
            .Where(x => x.Text.Contains($"data-track-event=\"{name}\"", StringComparison.Ordinal)
                || x.Text.Contains($"\"{name}\" : null", StringComparison.Ordinal))
            .Select(x => WebSources.Relative(RepoRoot, x.File))
            .ToList();

        Assert.Empty(offenders);
    }

    // The control: the guard reads the markers that DO stay, so the empty answer above is not a scan that matched nothing.
    [Fact]
    public void TheMarketingConversionAndTheWorkspaceTileException_StayEmitted()
    {
        // #11962 — the marker is drawn unless the server already counted the lead (`counted=1`).
        Assert.Contains("data-track-event=\"@(Counted ? null : \"generate_lead\")\"", Read("src/Web/FlowOS.Web.UI/Components/Pages/Public/ConversionFormPage.razor"));
        // The «Меню» board's tiles and rows carry it through one constant (#10828 layer 7b removed the old grid that wrote it inline).
        var launcher = Read("src/Web/FlowOS.Web.UI/Components/Shared/LauncherSheet.razor");
        Assert.Contains("private const string TileOpenEvent = \"workspace_tile_open\";", launcher);
        Assert.Contains("data-track-click=\"@TileOpenEvent\"", launcher);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
