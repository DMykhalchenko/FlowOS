using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// #7793 — a sheet must not keep a `transform` once its entrance has played. A `transform` (even translateY(0), even
// `none` reached by interpolation: the browser computes the end of translateY(100%) → none as matrix(1,0,0,1,0,0)) makes the
// sheet the CONTAINING BLOCK of every `position: fixed` descendant, which is then placed against the sheet and clipped by
// its overflow instead of the viewport. `animation-fill-mode: both|forwards` is what keeps it: measured live, a fixed child
// at top:100px;left:100px drew at (390, 647) inside the launcher sheet before, and at (100, 100) with `backwards`.
// The entrance only needs its `from` state during the delay, so `backwards`.
public sealed class SheetContainingBlockGuardTests
{
    private static readonly string[] SheetStylesheets =
    [
        "src/Web/FlowOS.Web.UI/Components/Shared/FlowSheetPanel.razor.css",
        "src/Web/FlowOS.Web.UI/Components/Shared/LauncherSheet.razor.css",
        "src/Web/FlowOS.Web.UI/Components/Shared/FlowMasterDetail.razor.css",
    ];

    private static readonly Regex Animation = new(@"animation\s*:\s*(?<value>[^;]+);", RegexOptions.Compiled);
    private static readonly Regex Comments = new(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);

    [Fact]
    public void NoSheetEntrance_KeepsItsTransformAfterTheAnimation()
    {
        var offenders = new List<string>();
        var seen = 0;

        foreach (var relative in SheetStylesheets)
        {
            var css = Comments.Replace(File.ReadAllText(Path.Combine(RepoRoot(), relative)), string.Empty);
            foreach (Match m in Animation.Matches(css))
            {
                var value = m.Groups["value"].Value;
                if (value.Trim() == "none")
                    continue;

                seen++;
                if (Regex.IsMatch(value, @"\b(both|forwards)\b"))
                    offenders.Add($"{relative}: animation: {value.Trim()}");
            }
        }

        // The control: the sweep must have looked at the entrances (the five of the three sheets), not at nothing.
        Assert.True(seen >= 5, $"expected the sheets' entrance animations, found {seen}");
        Assert.True(offenders.Count == 0,
            "A sheet's entrance keeps its transform (fill-mode both/forwards), so every position:fixed descendant of the sheet is\n"
            + "placed and clipped by it. Use `backwards` (#7793):\n" + string.Join('\n', offenders));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
