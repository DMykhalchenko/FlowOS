using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #10953 (board DeskCalMonth) — a month cell from 768 px holds its date, three rows and «+N ще» inside its own box. The base cell's explicit `min-height: 56px` turned the grid item's automatic minimum
// off, so a row track could shrink under its content (78.8 px against 84 px measured) and the button lay on the next row's date. The desk cell must give the automatic minimum back.
public sealed class FlowCalendarMonthCellCssGuardTests
{
    [Fact]
    public void TheDeskMonthCell_RestoresTheContentFloorOfItsRow()
    {
        var css = Regex.Replace(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowCalendar.razor.css")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var desk = Regex.Match(css, @"@media \(min-width: 768px\)\s*\{.*?\.fcal-shell--month \.fcal-cell\s*\{([^}]*)\}", RegexOptions.Singleline);
        Assert.True(desk.Success);
        Assert.Contains("min-height: auto", desk.Groups[1].Value);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir!.FullName;
    }
}
