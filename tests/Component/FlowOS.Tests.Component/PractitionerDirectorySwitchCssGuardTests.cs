// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #11956 — on a phone the catalogue switch «Заняття · Усі · Викладачі · Простори» ran past the right edge at 360 px (a common Android width): its cells were as wide as their labels plus a
// fixed side room, so the four needed about 341 px of a 320 px column. Now the capsule is as wide as the column and its `auto` tracks share what the labels leave, with a floor of 8 px a side.
// The cell rule must repeat the component's selector: a shorter one lost its padding to `.seg:not(.seg-filled):not(.seg-tabs) .seg-item` (staging measured 14 px where 16 was written).
// A stylesheet guard, because bUnit renders no CSS; the geometry itself is measured live at 360 and 390.
public sealed class PractitionerDirectorySwitchCssGuardTests
{
    [Fact]
    public void OnAPhone_TheSwitchFillsTheColumn_AndItsCellsShareTheRoom()
    {
        var phone = PhoneBlock();

        Assert.Matches(@"\.seg\.pd-switch:not\(\.seg-filled\):not\(\.seg-tabs\)\s*\{[^}]*grid-auto-columns:\s*auto;[^}]*width:\s*100%;", phone);
        Assert.DoesNotContain("grid-auto-columns: max-content", phone);
        // Still scrolls sideways once even the floor does not fit (a system text scale), rather than running past the screen.
        Assert.Matches(@"overflow-x:\s*auto;", phone);
    }

    [Fact]
    public void OnAPhone_TheCellRule_OutranksTheComponentsOwn()
    {
        Assert.Matches(@"\.seg\.pd-switch:not\(\.seg-filled\):not\(\.seg-tabs\)\s+\.seg-item\s*\{[^}]*padding-inline:\s*8px;", PhoneBlock());
    }

    private static string PhoneBlock()
    {
        var css = Regex.Replace(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Public", "PractitionerDirectoryPage.razor.css")),
            @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        // The page has more than one phone block: take the one that styles the switch, up to the next @media.
        var rule = css.IndexOf(".pd-switch-wrap ::deep .seg.pd-switch", StringComparison.Ordinal);
        Assert.True(rule >= 0, "nothing styles the catalogue switch on a phone any more");
        var start = css.LastIndexOf("@media (max-width: 599px)", rule, StringComparison.Ordinal);
        Assert.True(start >= 0, "the switch rule is no longer inside the phone block");
        var end = css.IndexOf("@media", rule, StringComparison.Ordinal);
        return end < 0 ? css[start..] : css[start..end];
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }
}
