// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// Owner, 2026-10-21: «кнопка фильтра видна поверх открытой шторки на мобильном». The filter's FAB is the feed's: while a detail sheet is open (FlowMasterDetail puts `.fmd-detail-open`
// on its wrapper) the phone part of FlowFilter is not drawn. A stylesheet guard, like FeedClassRowLineCssGuardTests: the claim itself is measured live (the FAB's display with a
// sheet open and shut), and a source guard stops the rule being dropped later.
public sealed class FlowFilterFabUnderSheetCssGuardTests
{
    [Fact]
    public void WhileADetailSheetIsOpen_ThePhonePartOfTheFilterIsNotDrawn()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowFilter.razor.css");
        var master = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowMasterDetail.razor");

        // The positive halves in the same test (verify gate 3): the class the rule keys on must exist in the primitive, and the phone part it hides must exist in the stylesheet.
        Assert.Contains("fmd-detail-open", master);
        Assert.Contains(".ff-phone", css);
        Assert.Matches(@"body:has\(\.fmd-detail-open\)\s+\.ff-phone\s*\{\s*display:\s*none;", css);
    }

    // The studio's request sheet (S6d) is not a FlowMasterDetail detail, so it carries its own rule — and its own class must still exist in the sheet.
    [Fact]
    public void WhileTheHostingRequestSheetIsOpen_ThePhonePartOfTheFilterIsNotDrawn()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowFilter.razor.css");
        var sheet = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "HostingRequestSheet.razor");

        Assert.Contains("class=\"hrs\"", sheet);
        Assert.Matches(@"body:has\(\.hrs\)\s+\.ff-phone\s*\{\s*display:\s*none;", css);
    }

    // Owner, 2026-10-22 01:57: the FAB came back over the menu and the shell's sheets. Hidden under the launcher and under any sheet but the filter's own card.
    [Fact]
    public void WhileTheMenuOrAnotherSheetIsUp_ThePhonePartOfTheFilterIsNotDrawn_ButItsOwnCardKeepsItsFab()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowFilter.razor.css");
        var launcher = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "LauncherSheet.razor");
        var panel = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowSheetPanel.razor");

        Assert.Contains("ls-sheet", launcher);       // the classes the rule keys on exist where it says
        Assert.Contains("fsh-sheet", panel);
        Assert.Matches(@"body:has\(\.ls-sheet\)\s+\.ff-phone", css);
        Assert.Matches(@"body:has\(\.fsh-sheet:not\(\.ff-card\)\)\s+\.ff-phone\s*\{\s*display:\s*none;", css);
    }

    private static string ReadCss(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        return Regex.Replace(File.ReadAllText(Path.Combine([dir!, .. path])), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
