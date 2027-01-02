// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #11389 (board Detail and every phone sheet board, D52-X5): on a phone the detail sheet draws no scrollbar — a bar on a device with a mouse took 10 px of the right margin, and the
// boards' margins are 20 px either side — and its foot, the key, stands on a soft fade of the sheet's own ground with NO line above it (`data-dock-fade` on the boards). The hairline above the
// foot is the wide pane's (DeskDetail draws it), so FlowPanelActions keeps it outside the phone block.
public sealed class FlowMasterDetailPhoneSheetCssGuardTests
{
    private static readonly Regex Comments = new(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);

    [Fact]
    public void ThePhoneSheet_DrawsNoScrollbar_WhetherItsRootOrItsBodyIsTheScroller()
    {
        var css = Read("Shared", "FlowMasterDetail.razor.css");

        Assert.Matches(new Regex(@"\.fmd--sheet\.fmd-detail-open > \.fmd-detail \{[^}]*animation:\s*fmd-sheet-in[^}]*scrollbar-width:\s*none;"), css);
        Assert.Matches(new Regex(@"\.fmd--sheet\.fmd-detail-open > \.fmd-detail::-webkit-scrollbar\s*\{\s*width:\s*0;\s*height:\s*0;"), css);
        Assert.Matches(new Regex(@"> \.fmd-detail-body \{[^}]*overflow-y:\s*auto;[^}]*scrollbar-width:\s*none;"), css);
        Assert.Matches(new Regex(@"> \.fmd-detail-body::-webkit-scrollbar\s*\{\s*width:\s*0;\s*height:\s*0;"), css);
    }

    [Fact]
    public void ThePhoneSheetFoot_HasNoLine_AndAFadeAboveIt()
    {
        var css = Read("Shared", "FlowMasterDetail.razor.css");

        Assert.Matches(new Regex(@"::deep > \.fpa:not\(\[class\*=""fpa--""\]\) \{[^}]*position:\s*relative;\s*border-top:\s*0;"), css);
        Assert.Matches(new Regex(@"::deep > \.fpa:not\(\[class\*=""fpa--""\]\)::before \{[^}]*bottom:\s*100%;[^}]*height:\s*var\(--dock-fade-ramp\);[^}]*linear-gradient\(to top,\s*var\(--sheet-bottom\),\s*transparent\);[^}]*pointer-events:\s*none;"), css);
    }

    // The control: the wide pane keeps its hairline (DeskDetail, TabletSplit) — the foot's own rule still declares it, and only the phone block removes it.
    [Fact]
    public void TheWidePaneFoot_KeepsItsHairline()
    {
        var foot = Read("Shared", "FlowPanelActions.razor.css");

        Assert.Matches(new Regex(@"\.fpa \{[^}]*border-top:\s*1px solid var\(--line-row\);"), foot);
    }

    // #14082 — a card a settings category opens is a sheet over its list. Hidden with the surface's own list, the row lost the focus and could not get it back.
    [Fact]
    public void TheSettingsSurface_HidesItsOwnList_AndNotTheListOfACardInsideIt()
    {
        var css = Read("Pages", "Settings", "SettingsPage.razor.css");

        Assert.Matches(new Regex(@"\.settings-surface:not\(\.is-list\) ::deep > \.fmd\.fmd-detail-open > \.fmd-master \{\s*display:\s*none;"), css);
        Assert.DoesNotMatch(new Regex(@"::deep \.fmd\.fmd-detail-open > \.fmd-master \{\s*display:\s*none;"), css);
    }

    private static string Read(params string[] under)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        return Comments.Replace(File.ReadAllText(WebSources.Resolve(Path.Combine([dir!, "src", "Web", "FlowOS.Web", "Components", .. under]))), string.Empty);
    }
}
