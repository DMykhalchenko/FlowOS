// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K5b: the dock is always four slots. A page without actions leaves the fourth invisible (visibility/opacity, same width), because a dock that changes from three keys to four moves the nav keys in x — the jerk the owner saw
// on the phone. The menu is loaded before «Меню» is pressed, not while the sheet slides in.
public sealed class DockFourSlotsGuardTests
{
    [Fact]
    public void FourthSlot_IsAlwaysInTheDom_AndTheDockIsFourWheneverItIsNotContextual()
    {
        var dock = ReadText("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowDock.razor");

        Assert.Contains(@"(Dock.ContextActive ? null : ""dock--four"")", dock);
        Assert.DoesNotContain(@"(HasActionsKey ? ""dock--four"" : null)", dock);
        Assert.Matches(@"dk-wrap dk-wrap--actions"" \+ \(HasActionsKey \? null : "" dk-wrap--idle""\)", dock);
    }

    [Fact]
    public void IdleSlot_HidesByVisibilityAndOpacity_NeverByDisplayOrWidth()
    {
        var css = StripComments(ReadText("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowDock.razor.css"));
        var idle = Regex.Match(css, @"\.dk-wrap--idle\s*\{([^{}]*)\}").Groups[1].Value;

        Assert.Contains("visibility: hidden", idle);
        Assert.Contains("opacity: 0", idle);
        Assert.DoesNotContain("display", idle);
        Assert.DoesNotContain("width", idle);
        Assert.Matches(@"\.dk-wrap--actions\s*\{[^{}]*transition:\s*opacity\s", css);
    }

    [Fact]
    public void Menu_IsWarmedWhenTheDockFirstRenders_AndKeptBetweenOpens()
    {
        var dock = ReadText("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowDock.razor");
        var sheet = ReadText("src", "Web", "FlowOS.Web", "Components", "Shared", "LauncherSheet.razor");

        Assert.Contains(@"<LauncherSheet Warm=""true"" OnLoaded=""MenuWarmed"" OnClose=""MenuWarmed"" />", dock);
        Assert.Contains("MenuCache.Snapshot = new Snapshot(", sheet);
        Assert.Contains("MenuCache.Snapshot is Snapshot cached", sheet);
    }

    [Fact]
    public void Calendar_RegistersItsDockFilterInOnInitialized_AndTheSheetReservesItsScrollbar()
    {
        var calendar = ReadText("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowCalendar.razor");
        var sheetCss = ReadText("src", "Web", "FlowOS.Web", "Components", "Shared", "LauncherSheet.razor.css");

        Assert.Matches(@"_weekStart = CurrentWeekStart\(\);\s*//[^\n]*\n\s*SyncDockFilter\(\);", calendar);
        Assert.Equal(2, Regex.Matches(sheetCss, @"scrollbar-gutter:\s*stable;").Count);
    }

    private static string StripComments(string css) => Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string ReadText(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine([dir!, .. path]));
    }
}
