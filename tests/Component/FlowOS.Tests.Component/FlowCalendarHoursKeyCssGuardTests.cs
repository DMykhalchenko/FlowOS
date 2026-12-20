// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K10f (board DeskCalWeekHours): the «Видимі години» popover lies in one layer above the filter row — the filter's own parts carry z-index up to 31 inside the same pinned header — and its key «Години · авто 09–20 ▾» is a
// raised pill 40 like «Сьогодні», pressed in (with the K11 line) while the popover is open.
public sealed class FlowCalendarHoursKeyCssGuardTests
{
    [Fact]
    public void ThePopoverAndItsScrim_LieAboveEveryZIndexOfTheFilter()
    {
        var calendar = Css("FlowCalendar.razor.css");
        var filter = Css("FlowFilter.razor.css");
        var topOfFilter = Regex.Matches(filter, @"z-index:\s*(\d+)").Select(m => int.Parse(m.Groups[1].Value)).Max();
        var pop = int.Parse(Regex.Match(calendar, @"\.fcal-hours-pop\s*\{[^}]*z-index:\s*(\d+)").Groups[1].Value);
        var scrim = int.Parse(Regex.Match(calendar, @"\.fcal-hours-scrim\s*\{[^}]*z-index:\s*(\d+)").Groups[1].Value);

        Assert.True(pop > topOfFilter, $"the popover (z-index {pop}) must be above the filter's highest layer ({topOfFilter})");
        Assert.True(scrim > topOfFilter && scrim < pop);
    }

    [Fact]
    public void TheHoursKey_IsARaisedPill40_PressedInWhileOpen()
    {
        var css = Css("FlowCalendar.razor.css");
        var key = Regex.Match(css, @"\.fcal-hours\s*\{([^}]*)\}").Groups[1].Value;

        Assert.Contains("height: 40px", key);
        Assert.Contains("border: 0", key);
        Assert.Contains("background: var(--key-face-fill)", key);
        Assert.Contains("box-shadow: var(--key-raise)", key);
        Assert.Contains("font: 700 13px", key);
        Assert.Matches(@"\.fcal-hours:active,\s*\.fcal-hours\[aria-expanded=""true""\]\s*\{\s*box-shadow:\s*var\(--glyph-sunk\);", css);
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
