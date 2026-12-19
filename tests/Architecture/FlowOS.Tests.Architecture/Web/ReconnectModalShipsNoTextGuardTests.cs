using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #7236 — the reconnect banner's four messages were element text inside #components-reconnect-modal,
// hidden by CSS. A crawler, reader mode or AI reader takes textContent as the page, and cited them as
// visible errors on the production landing. The strings now ride in data-* attributes and
// circuit-reconnect.js builds the panel when the framework reports a state. Source-level because the
// leak is in the markup App.razor emits on every page, including anonymous static-SSR ones.
public sealed class ReconnectModalShipsNoTextGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot, relative));

    [Fact]
    public void ReconnectModal_HasNoChildContentInMarkup()
    {
        var app = Read("src/Web/FlowOS.Web/Components/App.razor");

        var modal = Regex.Match(app, @"<div id=""components-reconnect-modal""[^>]*>(?<inner>.*?)</div>", RegexOptions.Singleline);

        Assert.True(modal.Success, "App.razor no longer declares #components-reconnect-modal.");
        Assert.True(string.IsNullOrWhiteSpace(modal.Groups["inner"].Value),
            "#components-reconnect-modal must ship empty; its strings belong in data-* attributes (#7236).");
    }

    [Fact]
    public void ReconnectScript_BuildsThePanelsFromTheModalsDataAttributes()
    {
        var script = Read("src/Web/FlowOS.Web/wwwroot/js/circuit-reconnect.js");

        Assert.Contains("modal.dataset", script);
        Assert.Contains("replaceChildren", script);
        Assert.Contains("state === 'retrying'", script);
    }

    // #7504 / DEC-285 — the card is a BAND: a delay before it (a sub-second drop shows nothing), «Немає інтернету» only on navigator.onLine === false, no modal and no «Reload» key for a lost circuit,
    // the manual key only while the automatic reload cools down; the telemetry counts the band as shown when it was DRAWN, not when the state was reported.
    [Fact]
    public void ReconnectUi_IsABandWithADelay_AndTheTelemetryCountsWhatWasDrawn()
    {
        var script = Read("src/Web/FlowOS.Web/wwwroot/js/circuit-reconnect.js");
        var telemetry = Read("src/Web/FlowOS.Web/wwwroot/js/circuit-telemetry.js");
        var css = Read("src/Web/FlowOS.Web.UI/wwwroot/css/app.css");

        Assert.Matches(@"const BAND_DELAY_MS = [12]\d{3};", script);
        Assert.Contains("setTimeout(showBand, BAND_DELAY_MS)", script);
        Assert.Contains("navigator.onLine === false", script);
        Assert.Contains("'cooldown'", script);
        Assert.Contains("flow-reconnecting", script);
        Assert.Contains("flowos-reconnect-band", script);
        Assert.Contains("flowos-reconnect-band", telemetry);
        Assert.DoesNotContain("VISIBLE_STATES", telemetry);
        Assert.Contains(".flow-conn-band", css);
        Assert.DoesNotContain("box-shadow: var(--shadow-lg)", css[css.IndexOf("#components-reconnect-modal", StringComparison.Ordinal)..css.IndexOf("/* ── Tier / trust badge", StringComparison.Ordinal)]);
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
