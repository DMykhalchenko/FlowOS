// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K8 (board DeskCalendarHead): the month arrows ‹ › of the desktop calendar head are raised round keys 40, like «Сьогодні» beside them — the key face and the one raise, no outline. They were drawn flat
// (a 1px outline, no shadow) after the head moved to the keys' axis.
public sealed class FlowCalendarNavKeysCssGuardTests
{
    [Fact]
    public void DesktopNavKeys_AreRaisedRoundKeys_PressedInWithTheGlyphPress()
    {
        var css = Regex.Replace(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowCalendar.razor.css")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var desktop = Regex.Matches(css, @"\.fcal-nav-btn\s*\{([^{}]*)\}").Select(m => m.Groups[1].Value).Single(b => b.Contains("width: 40px"));

        Assert.Contains("background: var(--key-face-fill)", desktop);
        Assert.Contains("box-shadow: var(--key-raise)", desktop);
        Assert.Contains("border: 0", desktop);
        Assert.DoesNotContain("--line-1", desktop);
        Assert.Matches(@"\.fcal-nav-btn:active\s*\{\s*box-shadow:\s*var\(--glyph-press\);", css);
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
