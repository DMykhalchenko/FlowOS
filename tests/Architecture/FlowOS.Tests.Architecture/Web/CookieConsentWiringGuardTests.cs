namespace FlowOS.Tests.Architecture.Web;

// #3340 — guards the cookie-consent wiring that a component render cannot see: the document-level
// mount, the script include, and — the load-bearing one — that consent.js DEFAULTS TO DENIED. The
// consent-gated analytics tag layer (#2636) reads this state; if a refactor ever flipped the default
// to granted, every gated tag would fire before consent and the component tests (markup only) would
// stay green. This asserts the JS source directly so that regression is caught without a browser.
public sealed class CookieConsentWiringGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Read(string relative) =>
        File.ReadAllText(Path.Combine(RepoRoot, relative));

    [Fact]
    public void AppRazor_MountsTheNotice_AndLoadsConsentJs()
    {
        var app = Read("src/Web/FlowOS.Web/Components/App.razor");
        Assert.Contains("<CookieConsent />", app);
        Assert.Contains("js/consent.js", app);
    }

    // DEC-331 / D40-K1,K3, #10029 — the notice is rendered on the marketing routes only, the GTM container
    // meta on marketing and app but never on `none` (/s, /p, /help, the booking, /embed/*). If either were
    // put back outside the AnalyticsRoutes gate, GTM could load on /s, /p and in the widget, and a render
    // test of one route would not notice.
    // #7533 (D32-L1, DEC-293) — without a configured GTM container no tag can load, so there is nothing to ask consent for:
    // the notice is absent. Asserted on the property the mount reads, with the config key it reads.
    [Fact]
    public void AppRazor_ShowsTheNoticeOnlyWhereTheGtmContainerIsConfigured()
    {
        var app = Read("src/Web/FlowOS.Web/Components/App.razor");

        Assert.Matches(@"private bool ShowAnalytics =>\s*!string\.IsNullOrWhiteSpace\(Configuration\[""Analytics:Gtm:ContainerId""\]\)\s*&&", app);
    }

    [Fact]
    public void AppRazor_GatesTheNoticeOnMarketing_AndTheGtmMetaOffTheUntaggedRoutes()
    {
        var app = Read("src/Web/FlowOS.Web/Components/App.razor");

        Assert.Contains("AnalyticsRoutes.IsMarketing", app);
        Assert.Matches(@"@if \(ShowAnalytics\)\s*\{\s*@\*[^*]*\*@?[\s\S]{0,400}<CookieConsent />", app);
        Assert.Matches(@"!string\.IsNullOrWhiteSpace\(gtmContainer\)\s*&&\s*RouteKind\s*!=\s*FlowOS\.Web\.Analytics\.AnalyticsRouteKind\.None", app);
    }

    // #11335 — a choice made on a marketing page rides into the app (the container loads there after consent), so the app carries the MANAGER: the same markup,
    // mounted only on app routes and only where a container is configured, and never showing the notice by itself. Without the mount the «Cookie» row of the
    // settings opens nothing and a person cannot withdraw a consent they gave elsewhere.
    [Fact]
    public void AppRazor_MountsTheManagerOnlyOnAppRoutes_WhereTheContainerIsConfigured()
    {
        var app = Read("src/Web/FlowOS.Web/Components/App.razor");

        Assert.Matches(@"private bool ShowConsentManager =>\s*!string\.IsNullOrWhiteSpace\(Configuration\[""Analytics:Gtm:ContainerId""\]\)\s*&&\s*RouteKind == FlowOS\.Web\.Analytics\.AnalyticsRouteKind\.App;", app);
        Assert.Matches(@"else if \(ShowConsentManager\)\s*\{[\s\S]{0,600}<CookieConsent ManagerOnly=""true"" />", app);
    }

    [Fact]
    public void ConsentJs_ShowsNoFirstVisitNotice_ForTheManagerOnlyMount()
    {
        var js = Read("src/Web/FlowOS.Web/wwwroot/js/consent.js");

        Assert.Contains("if (!state.decided && !root.hasAttribute('data-cc-manager-only')) show(false);", js);
    }

    [Fact]
    public void ConsentJs_DefaultsToDenied()
    {
        var js = Read("src/Web/FlowOS.Web/wwwroot/js/consent.js");

        // Scope to the denied() baseline so accept-all's legitimate `analytics: true` doesn't fool the
        // check. If a refactor flips this default to granted, this fails rather than shipping silently.
        var match = System.Text.RegularExpressions.Regex.Match(
            js, @"function denied\(\)\s*\{(?<body>.*?)\}", System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.True(match.Success, "denied() baseline factory not found in consent.js");
        var body = match.Groups["body"].Value;

        Assert.Contains("essential: true", body);   // strictly-necessary is always on
        Assert.Contains("analytics: false", body);
        Assert.Contains("marketing: false", body);
        Assert.Contains("decided: false", body);
        Assert.DoesNotContain("analytics: true", body);
        Assert.DoesNotContain("marketing: true", body);
    }

    [Fact]
    public void ConsentJs_DispatchesTheChangeEvent_TheTagLayerSubscribesTo()
    {
        var js = Read("src/Web/FlowOS.Web/wwwroot/js/consent.js");
        // #2636's tag layer upgrades Consent Mode off this event; renaming it silently would decouple
        // the gate. Pin the contract.
        Assert.Contains("flowos:consent-changed", js);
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
