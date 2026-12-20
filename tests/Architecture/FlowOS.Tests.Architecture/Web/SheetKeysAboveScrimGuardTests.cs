// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #9382 — from 768 px the keys of a surface are drawn by FlowPanelActions, a sticky bar in the page. A FlowSheet's scrim sits at z-index 27 over the whole page, so
// the bar must rise into the dock's own band (29-31) while a sheet is open; otherwise the keys of a sheet that hands its own keys to the dock (the wizard's «Обрати»)
// lie under the scrim and a click on them closes the sheet without choosing.
public sealed class SheetKeysAboveScrimGuardTests
{
    private static readonly string WebRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private const int ScrimZIndex = 27;

    [Fact]
    public void ThePanelActionsBar_RisesAboveTheSheetScrim_WhileASheetIsOpen()
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, "..", "FlowOS.Web.UI", "wwwroot", "css", "app.css")));

        var rule = Regex.Match(css, @"body:has\(\.fsh-scrim\)\s+\.fpa\s*\{[^}]*z-index\s*:\s*(\d+)", RegexOptions.Singleline);

        Assert.True(rule.Success, "app.css must raise `.fpa` above the sheet scrim while a `.fsh-scrim` is open (#9382).");
        Assert.True(int.Parse(rule.Groups[1].Value) > ScrimZIndex, $"the bar's z-index must exceed the scrim's {ScrimZIndex}.");
    }

    // #11241 — a sheet with a foot of its own must not share the screen with the foot of the page behind it (the same keys, drawn twice, one strip beside the sheet at 1440).
    [Fact]
    public void ThePageFoot_StepsAside_WhileASheetDrawsItsOwn()
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, "..", "FlowOS.Web.UI", "wwwroot", "css", "app.css")));

        Assert.Matches(@"@media\s*\(min-width:\s*1024px\)\s*\{\s*body:has\(\.fsh-sheet \.fpa\)\s+\.fpa:not\(\.fsh-sheet \.fpa\)\s*\{[^}]*display\s*:\s*none", css);
    }

    [Fact]
    public void TheScrim_StillSitsAtTheIndexThisGuardAssumes()
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, "Components", "Shared", "FlowSheetPanel.razor.css")));

        Assert.Matches(@"\.fsh-scrim\s*\{[^}]*z-index\s*:\s*27\s*;", css);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
