// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13954 (board DockPrimaryCalendar): the row of chips fades only on the side that has more to scroll to. The pressed area of a chip reaches past it, so the row keeps that much room after the last
// one: without it a row that fits counts as scrollable and its last chip is drawn cut.
public sealed class FlowFilterChipFadeCssGuardTests
{
    [Fact]
    public void TheRow_HasRoomForThePressedAreaOfItsLastChip()
    {
        var css = Css("FlowFilter.razor.css");
        var reach = int.Parse(Regex.Match(css, @"\.ff-chip-key::after,\s*\.ff-chip::after\s*\{[^}]*inset:\s*-(\d+)px").Groups[1].Value);
        var room = int.Parse(Regex.Match(css, @"\.ff-chipline\s*\{[^}]*padding-inline-end:\s*(\d+)px").Groups[1].Value);

        Assert.True(reach > 0);
        Assert.True(room >= reach, $"the row keeps {room}px after its last chip, the pressed area reaches {reach}px past it");
    }

    private static string Css(string file)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return Regex.Replace(File.ReadAllText(WebSources.Resolve(Path.Combine(dir!, "src", "Web", "FlowOS.Web", "Components", "Shared", file))), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
