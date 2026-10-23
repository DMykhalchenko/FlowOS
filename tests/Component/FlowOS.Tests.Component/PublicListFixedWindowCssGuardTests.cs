using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #6824 — a public list of practitioners or studios is a fixed-height window with its own scroll
// (component-canon §6e), so it never lengthens the page. The rule is two CSS declarations and a
// removed one would pass every markup test while silently restoring the unbounded list; this guard
// is the regression net, the same shape as StudioPublicHomeColumnBoundCssGuardTests (#5500).
// The directory left this guard with #7574: its board draws cards that the page scrolls, not a window.
public sealed class PublicListFixedWindowCssGuardTests
{
    [Theory]
    [InlineData("StudioPublicHomePage.razor.css", ".sh-window")]
    public void Window_IsHeightCapped_AndScrollsWithVisibleChrome(string file, string selector)
    {
        var css = Regex.Replace(ReadCss(file), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var rule = Regex.Match(css, Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(rule.Success, $"{file} has no {selector} rule — the list's fixed window is gone.");

        var body = rule.Groups["body"].Value;
        Assert.Contains("max-height: min(24rem, 60vh)", body);
        Assert.Contains("overflow-y: auto", body);
        Assert.DoesNotContain("scroll-chrome-none", body);
    }

    private static string ReadCss(string file)
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Public", file);
        Assert.True(File.Exists(path), $"{file} not found at {path}");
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
