using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #9246 — the booking sheet over /p/{slug}?book= opens, switches and closes through plain links, and every link click wrote a history entry, so Back walked
// every sheet state. `public-booking-sheet.js` leaves ONE entry for the open, replaces a switch, and closes with the browser's own back.
// The behaviour itself — history.length over real clicks, then Back — is driven in a browser (see the PR).
public sealed class PublicBookingSheetScriptGuardTests
{
    private static string Web(params string[] parts) => File.ReadAllText(Path.Combine([FindRepoRoot(), "src", "Web", "FlowOS.Web", .. parts]));

    private static string Script => Web("wwwroot", "js", "public-booking-sheet.js");

    [Fact]
    public void TheScript_IsLoadedByTheAppShell_AndActsOnTheSheetLinks()
    {
        Assert.Contains("js/public-booking-sheet.js", Web("Components", "App.razor"));
        Assert.Contains("bk-sheet-scrim", Script);
        Assert.Contains("bk-sheet-close", Script);
        Assert.Contains("bk-sheet-scrim", Web("Components", "Pages", "Public", "BookingPage.razor"));
    }

    [Fact]
    public void ASwitchOrAnUnownedClose_Replaces_AndAnOwnedClose_GoesBack()
    {
        var script = Script;

        Assert.Matches(new Regex(@"navigateTo\(href, \{ replaceHistoryEntry: true \}\)"), script);
        Assert.Contains("window.location.replace(href)", script);
        Assert.Contains("window.history.back()", script);
    }

    [Fact]
    public void ASwipeDown_ClosesThroughTheScrimPath_OnTheMove()
    {
        var script = Script;

        Assert.Contains("'touchmove'", script);
        Assert.Contains("'touchcancel'", script);
        Assert.Contains("sheet.scrollTop <= 0", script);
        Assert.Contains("closeTo(scrim.href)", script);
        Assert.Contains("CLOSE_SWIPE = 60", script);
    }

    [Fact]
    public void AClickThatAsksForSomethingElse_IsLeftToTheBrowser()
    {
        Assert.Matches(new Regex(@"e\.defaultPrevented \|\| e\.button !== 0 \|\| e\.metaKey \|\| e\.ctrlKey \|\| e\.shiftKey \|\| e\.altKey"), Script);
        Assert.Contains("link.origin !== window.location.origin", Script);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
