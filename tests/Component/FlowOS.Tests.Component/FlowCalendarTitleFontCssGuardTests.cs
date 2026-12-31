using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// #8201 C1, owner 2026-10-21 (D13-R7): the title of «Календар» from 768 px is Cormorant 24px as the boards DeskCalMonth / DeskCalWeek set it — not the app's
// --serif, which is what the first build used and what the owner called a departure from the board. A style, so a style test: the rule names the display token.
public sealed partial class FlowCalendarTitleFontCssGuardTests
{
    [GeneratedRegex(@"\.fcal-title\s*\{[^}]*font:\s*[^;]*24px[^;]*var\(--display\)", RegexOptions.Singleline)]
    private static partial Regex TitleRule();

    [Fact]
    public void TheDesktopTitle_IsCormorant24_ThroughTheDisplayToken()
    {
        var css = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowCalendar.razor.css"));

        Assert.Matches(TitleRule(), css);
    }

    [Fact]
    public void TheDisplayToken_NamesCormorantFirst_AndTheFontIsShippedForCyrillicAndLatin()
    {
        var theme = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css"));

        Assert.Matches(@"--display:\s*'Cormorant Garamond'", theme);
        foreach (var subset in new[] { "cyrillic", "latin" })
            Assert.True(File.Exists(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "fonts", $"cormorant-garamond-{subset}.woff2")), $"cormorant-garamond-{subset}.woff2 is missing");
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
