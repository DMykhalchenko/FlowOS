using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #9025 — a tab of the public desk frame is a link (a place in the URL, shareable, works before a circuit), and a link click writes a history entry, so
// Back walked every tab. `public-tabs.js` makes the click replace the entry. It is a plain delegated script because the public pages are static SSR.
// The behaviour itself — history.length over real clicks, Back, a Ctrl-click — is driven in a browser (see the PR).
public sealed class PublicTabsScriptGuardTests
{
    private static string Web(params string[] parts) => File.ReadAllText(Path.Combine([FindRepoRoot(), "src", "Web", "FlowOS.Web", .. parts]));

    private static string Script => Web("wwwroot", "js", "public-tabs.js");

    [Fact]
    public void TheScript_IsLoadedByTheAppShell_AndActsOnTheDeskFrameTabs()
    {
        Assert.Contains("js/public-tabs.js", Web("Components", "App.razor"));
        Assert.Contains("a.pub-desk-tab[href]", Script);
        Assert.Contains("pub-desk-tab", Web("..", "FlowOS.Web.UI", "Components", "Shared", "PublicDeskFrame.razor"));
    }

    [Fact]
    public void TheClick_ReplacesTheHistoryEntry_ThroughTheCircuitWhenThereIsOne_AndTheDocumentWhenThereIsNot()
    {
        var script = Script;

        Assert.Matches(new Regex(@"navigateTo\(link\.href, \{ replaceHistoryEntry: true \}\)"), script);
        Assert.Contains("window.location.replace(link.href)", script);
    }

    [Fact]
    public void AClickThatAsksForSomethingElse_IsLeftToTheBrowser()
    {
        var script = Script;

        Assert.Matches(new Regex(@"e\.defaultPrevented \|\| e\.button !== 0 \|\| e\.metaKey \|\| e\.ctrlKey \|\| e\.shiftKey \|\| e\.altKey"), script);
        Assert.Contains("link.origin !== window.location.origin", script);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
