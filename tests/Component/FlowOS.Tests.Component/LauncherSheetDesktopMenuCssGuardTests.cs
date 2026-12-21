using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// Guard for #9126: from 1024 px the «Меню» panel sits on the rail's edge (board DeskKeyStyleMenu: left 118px, bottom 14px)
// and stacks above the page's own controls — FlowFilter's row is z-index 31. bUnit has no layout engine, so this asserts
// the committed CSS keeps the anchor and the stacking order the board draws: scrim 7 · panel 8 · rail 9.
public sealed class LauncherSheetDesktopMenuCssGuardTests
{
    private const int FilterRowZ = 31;

    [Fact]
    public void DesktopMenuPanel_IsAnchoredToTheRailEdge_NotCentred()
    {
        var rule = DesktopRule(ReadCss("LauncherSheet.razor.css"), @"\.ls-sheet--menu\s*\{(?<body>[^}]*left:\s*118px[^}]*)\}");

        Assert.Contains("right: auto", rule);
        Assert.Contains("margin-inline: 0", rule);
        Assert.Contains("bottom: 14px", rule);
    }

    [Fact]
    public void DesktopMenuPanelAndScrim_StackAboveTheFilterRow_AndBelowTheRail()
    {
        var launcher = ReadCss("LauncherSheet.razor.css");
        var panelZ = ZIndex(DesktopRule(launcher, @"\.ls-sheet--menu\s*\{(?<body>[^}]*left:\s*118px[^}]*)\}"));
        var scrimZ = ZIndex(DesktopRule(launcher, @"\.ls-scrim--menu\s*\{(?<body>[^}]*)\}"));
        var railZ = ZIndex(DesktopRule(ReadCss("FlowRail.razor.css"), @"\.frl\s*\{(?<body>[^}]*)\}"));

        Assert.True(scrimZ > FilterRowZ, "the scrim must blur the filter row, not sit under it (#9126).");
        Assert.True(panelZ > scrimZ, "the panel is drawn above its scrim.");
        Assert.True(railZ > panelZ, "the rail stays sharp above the scrim, as on the board.");
    }

    // D52-K6: a key on a photo has no light shadow. The «Я» card's round keys sit on the photo's dark foot only when the card has a photo.
    [Fact]
    public void CardKeysOnAPhoto_TakeTheMediaShadow_AndBareCardKeysDoNot()
    {
        var css = ReadCss("LauncherSheet.razor.css");

        Assert.Matches(@"\.dp-card:not\(\.dp-card--bare\) \.dp-btn\s*\{[^}]*box-shadow:\s*var\(--key-raise-on-media\)", css);
        Assert.Matches(@"\.dp-btn\s*\{[^}]*box-shadow:\s*var\(--glyph-raise\)", css);
    }

    private static string DesktopRule(string css, string pattern)
    {
        var desktop = css[css.LastIndexOf("@media (min-width: 1024px)", StringComparison.Ordinal)..];
        var match = Regex.Match(desktop, pattern, RegexOptions.Singleline);
        Assert.True(match.Success, $"no rule matching {pattern} in the 1024 px block.");
        return match.Groups["body"].Value;
    }

    private static int ZIndex(string body)
    {
        var match = Regex.Match(body, @"z-index:\s*(?<z>\d+)");
        Assert.True(match.Success, "rule carries no z-index.");
        return int.Parse(match.Groups["z"].Value);
    }

    private static string ReadCss(string name)
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", name);
        Assert.True(File.Exists(path), $"{name} not found at {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
