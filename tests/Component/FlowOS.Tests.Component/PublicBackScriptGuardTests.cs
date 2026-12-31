using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #8850 (D52-S8) — the «‹» of the public headers is a plain delegated script (`public-back.js`) because the public pages are static SSR and the
// visitor may never get a circuit. This pins the two states by shape: shown only when there is a FlowOS page behind (an in-app entry of Blazor's
// own, or a same-origin referrer), absent on a cold entry; and that every public header carries the hidden button. The behaviour itself — a real
// tap, an entry from outside, the standalone PWA — is driven in a browser (see the PR).
public sealed class PublicBackScriptGuardTests
{
    private static string Web(params string[] parts) => File.ReadAllText(WebSources.Resolve(Path.Combine([FindRepoRoot(), "src", "Web", "FlowOS.Web", .. parts])));

    private static string Script => Web("wwwroot", "js", "public-back.js");

    [Fact]
    public void TheScript_IsLoadedByTheAppShell_AndDrivesTheMarkedButton()
    {
        Assert.Contains("js/public-back.js", Web("Components", "App.razor"));
        Assert.Contains("[data-pub-back]", Script);
    }

    [Fact]
    public void TheButton_IsShownOnlyWhenFlowOSHasAPageBehind_AndHiddenOnAnEntryFromOutside()
    {
        var script = Script;

        // The page before is FlowOS's own when a same-origin link was clicked and the load it caused is this one. document.referrer cannot say:
        // the app sends Referrer-Policy: no-referrer, so it is empty on every load.
        Assert.DoesNotContain("document.referrer", script.Replace("`document.referrer`", ""));
        Assert.Matches(new Regex(@"link\.origin !== window\.location\.origin\) return;\s*writeMark\(\)"), script);
        Assert.Matches(new Regex(@"Date\.now\(\) - at < MARK_TTL"), script);
        // A link opened in a new tab has nothing behind it, whatever the mark says.
        Assert.Matches(new Regex(@"marked && window\.history\.length > 1"), script);
        // A circuit's own navigation is a FlowOS page behind.
        Assert.Matches(new Regex(@"state\._index > 0"), script);
        // The answer belongs to the history entry, so a reload and Back/Forward over it repeat it.
        Assert.Contains("flowosBack", script);
        Assert.Contains("replaceState", script);
        // The decision is written to `hidden`, so the markup default (hidden) is the outside state.
        Assert.Matches(new Regex(@"buttons\[i\]\.hidden = !show"), script);
    }

    [Fact]
    public void TheButton_GoesBackThroughTheBrowserHistory()
    {
        Assert.Contains("window.history.back()", Script);
    }

    [Fact]
    public void TheButton_IsLookedForAgainAfterAnInAppNavigation()
    {
        var script = Script;

        Assert.Contains("'enhancedload'", script);
        Assert.Contains("'popstate'", script);
        Assert.Contains("MutationObserver", script);
    }

    [Theory]
    [InlineData("Components/Shared/PublicHero.razor", "pub-hero-back")]
    [InlineData("Components/Shared/PublicDeskFrame.razor", "pub-desk-back")]
    [InlineData("Components/Layout/LandingLayout.razor", "lp-nav-back")]
    public void EveryPublicHeader_CarriesTheHiddenButton(string file, string cssClass)
    {
        // The class list may go on past the host's own class: D52-K14 N3 gives the key «flow-round-key» (a raised round key) beside it.
        Assert.Matches(new Regex($@"<PublicBackButton( OnBack=""OnBack"")? Class=""{cssClass}( [a-z-]+)*"" />"), Web(file.Split('/')));

        // The button's markup belongs to PublicBackButton, so the host's scoped stylesheet reaches it only through ::deep, and `display: flex`
        // would otherwise beat the `hidden` attribute.
        var css = Web(file.Split('/').SkipLast(1).Append(Path.GetFileName(file) + ".css").ToArray());
        Assert.Matches(new Regex($@"::deep \.{cssClass}\[hidden\] \{{ display: none; \}}"), css);
    }

    [Fact]
    public void TheButtonComponent_IsHiddenByDefault_AndNamedForScreenReaders()
    {
        var markup = Web("Components", "Shared", "PublicBackButton.razor");

        Assert.Contains("data-pub-back hidden", markup);
        Assert.Contains("PublicHeader.Back", markup);
        Assert.Contains("PublicHeader.Back", File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Resources", "Localization", "PublicResource.resx")));
        Assert.Contains("PublicHeader.Back", File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Resources", "Localization", "PublicResource.uk.resx")));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
