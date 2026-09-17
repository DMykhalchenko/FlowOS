using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #5500 — the right column (Розклад/Абонементи/Викладачі/Сторінки, wrapped in `.sh-col-right`) is
// bounded to a fixed viewport band rather than growing unbounded with the row count, which measured
// 537px against the left column's 253px on staging at 1440px. #5500 itself left the choice among
// accept/cap/filler open for a canon decision; capping is this change's pick, recorded in spec.md's
// Page regions section, not an owner ruling. The bound is a scrollable `max-height`, not a computed
// match against the sibling column — CSS Grid cannot cap one track by another's content height
// without JS measurement. This guard is the regression net: a reader restoring plain auto-placement
// (dropping the wrap, or the max-height/overflow-y pair) would silently reintroduce the unbounded
// column with no failing assertion anywhere else.
public sealed class StudioPublicHomeColumnBoundCssGuardTests
{
    [Fact]
    public void RightColumn_IsHeightBounded_WithVisibleScroll()
    {
        var css = ReadCss();

        // #5802 — `.sh-col-right` now also carries a base (mobile) rule with its own gap but no
        // height bound (the bound only applies once the >=48rem grid layout is active), so there
        // are two `.sh-col-right { ... }` blocks in the file. The regression this guards against
        // is the bound disappearing from BOTH, so it checks across every block rather than
        // assuming — as it used to — that only one exists.
        var rules = Regex.Matches(css, @"\.sh-col-right\s*\{(?<body>.*?)\n    \}", RegexOptions.Singleline);
        Assert.True(rules.Count > 0, "StudioPublicHomePage.razor.css has no .sh-col-right rule — the row regions' height bound is gone.");

        var bodies = rules.Select(m => Regex.Replace(m.Groups["body"].Value, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline)).ToList();
        Assert.Contains(bodies, b => b.Contains("max-height") && b.Contains("overflow-y: auto"));
        Assert.All(bodies, b => Assert.DoesNotContain("scroll-chrome-none", b));
    }

    private static string ReadCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web",
            "Components", "Pages", "Public", "StudioPublicHomePage.razor.css");
        Assert.True(File.Exists(path), $"StudioPublicHomePage.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
