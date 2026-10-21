using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Docs;

// #8174 — owner ruling 2026-10-21: the only visual source is the approved board in docs/ui/redesign/canvas/.
// The rule failed first time because the boards were laid NEXT to the old mockups and nothing removed the old
// ones: of 228 mockup.html under docs/ui, 142 never mentioned the redesign, and the tools led to them. A
// report would have said "done"; this is the check that does not. Every mockup either does not exist, or
// opens with `<!-- Board: canvas/<X>.html -->` on a board that exists, or opens with `<!-- No board: <reason> -->`
// AND its spec is a row marked «нет доски» in board-index.md — so a new mockup cannot be drawn on the side.
public sealed partial class MockupBoardGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string Canvas = Path.Combine(RepoRoot, "docs", "ui", "redesign", "canvas");
    private static readonly string IndexPath = Path.Combine(RepoRoot, "docs", "ui", "redesign", "board-index.md");

    [GeneratedRegex(@"^\s*<!--\s*Board:\s*canvas/([A-Za-z0-9]+)\.html")]
    private static partial Regex BoardLine();

    [GeneratedRegex(@"^\s*<!--\s*No board:\s*\S")]
    private static partial Regex NoBoardLine();

    [GeneratedRegex(@"\]\(canvas/([A-Za-z0-9]+)\.html\)")]
    private static partial Regex BoardLink();

    [Fact]
    public void EveryMockupCitesABoardOrIsAListedGap()
    {
        var index = File.ReadAllLines(IndexPath);
        var offenders = new List<string>();

        foreach (var mockup in Mockups())
        {
            var rel = Path.GetRelativePath(RepoRoot, mockup).Replace('\\', '/');
            var first = File.ReadLines(mockup).FirstOrDefault(l => l.Trim().Length > 0) ?? string.Empty;

            if (BoardLine().Match(first) is { Success: true } board)
            {
                if (!File.Exists(Path.Combine(Canvas, board.Groups[1].Value + ".html")))
                    offenders.Add($"{rel} — names board {board.Groups[1].Value}, which is not in canvas/");
            }
            else if (NoBoardLine().IsMatch(first))
            {
                var specDir = Path.GetRelativePath(Path.Combine(RepoRoot, "docs", "ui"), Path.GetDirectoryName(mockup)!).Replace('\\', '/');
                var needle = $"](../{specDir}/spec.md)";
                if (!index.Any(l => l.Contains(needle, StringComparison.Ordinal) && l.Contains("**нет доски**", StringComparison.Ordinal)))
                    offenders.Add($"{rel} — says «No board» but {specDir} is not a «нет доски» row of board-index.md");
            }
            else
            {
                offenders.Add($"{rel} — neither deleted, nor `<!-- Board: canvas/X.html -->`, nor `<!-- No board: reason -->` on its first line");
            }
        }

        Assert.True(offenders.Count == 0, "A mockup must not be a second visual source (#8174):\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void EveryBoardTheIndexNamesExists()
    {
        var missing = File.ReadAllLines(IndexPath)
            .SelectMany(l => BoardLink().Matches(l).Select(m => m.Groups[1].Value))
            .Distinct()
            .Where(b => !File.Exists(Path.Combine(Canvas, b + ".html")))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(missing.Count == 0, "board-index.md names boards that are not in canvas/: " + string.Join(", ", missing));
    }

    private static IEnumerable<string> Mockups() =>
        new[] { "pages", "components" }
            .Select(d => Path.Combine(RepoRoot, "docs", "ui", d))
            .SelectMany(d => Directory.EnumerateFiles(d, "*mockup*.html", SearchOption.AllDirectories));

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
