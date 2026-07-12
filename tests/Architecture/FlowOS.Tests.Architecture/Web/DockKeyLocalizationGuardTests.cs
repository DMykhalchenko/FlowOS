using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #2524 — a dock key's label must be localized, never a hardcoded literal.
//
// «Закрити» was hardcoded in ELEVEN detail sheets, and each one's comment justified it by pointing at
// the previous one — "to match EventDetail's dock-key convention". A convention that only works while
// the app has one language is not a convention; it is a defect waiting for a neighbour. It stayed
// invisible for as long as every key beside it happened to be Ukrainian too, and became plainly visible
// the moment a localized «Follow»/«Invite» landed next to it (#2519/#2543) and the dock started speaking
// two languages at once.
//
// The literal is gone. This guard exists so it cannot come back by the same route it spread: copy.
public sealed class DockKeyLocalizationGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // A DockKey's first argument is its LABEL. A bare string literal there is user-visible copy that no
    // translator will ever see.
    private static readonly Regex LiteralLabel = new(
        @"new\s+DockKey\s*\(\s*""|new\s*\(\s*""(?!\s*\))",
        RegexOptions.Compiled);

    [Fact]
    public void NoDockKeyCarriesAHardcodedLabel()
    {
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(
            Path.Combine(RepoRoot, "src/Web/FlowOS.Web"), "*.razor", SearchOption.AllDirectories))
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (!line.Contains("DockKey") && !line.Contains("new(\""))
                    continue;

                // Only lines that actually construct a key with a literal first argument.
                if (!Regex.IsMatch(line, @"(new\s+DockKey\s*\(|new\s*\()\s*""[^""]+""\s*,"))
                    continue;

                offenders.Add($"{Path.GetRelativePath(RepoRoot, file)}:{i + 1}  {line.Trim()}");
            }
        }

        Assert.True(
            offenders.Count == 0,
            "A dock key's label must come from a resource, not a literal — the dock is the one surface where a "
            + "hardcoded word sits directly beside a localized one, and the mismatch is invisible until the app "
            + "speaks a second language (#2524). Use Localizer[\"Detail.Close\"] and friends.\n"
            + string.Join("\n", offenders));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
