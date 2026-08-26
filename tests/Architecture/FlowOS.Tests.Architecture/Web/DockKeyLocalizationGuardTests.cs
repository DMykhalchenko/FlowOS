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

    [Fact]
    public void NoDockKeyCarriesAHardcodedLabel()
    {
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(
            Path.Combine(RepoRoot, "src/Web/FlowOS.Web"), "*.razor", SearchOption.AllDirectories))
        {
            foreach (var offence in FindOffences(File.ReadAllLines(file)))
                offenders.Add($"{Path.GetRelativePath(RepoRoot, file)}:{offence}");
        }

        Assert.True(offenders.Count == 0, Explanation + string.Join("\n", offenders));
    }

    // #4402 — the detector, extracted so it can be aimed at synthetic input by the self-test below.
    //
    // It used to match ANY `new("literal",` in ANY .razor, which is not what the rule says and not what
    // the comment above claims it does. That over-match failed a tier table on /pricing whose literals are
    // RESOURCE KEY NAMES — the very indirection this guard exists to require — so the guard was refusing
    // the fix for its own defect class. A guard that fires on the shape it is meant to reward teaches
    // people to route around it (here: move the table into a .cs file, which this scan does not read),
    // and a guard people route around is worse than none, because everyone still believes it is there.
    //
    // The rule is a DOCK KEY built with a literal label, so dock context is required: either the line
    // names DockKey itself, or the construction sits inside a dock-key collection being built a few lines
    // above. The look-back is what keeps a multi-line `keys.Add(\n    new("Закрити", ...))` in scope —
    // the exact shape of the #2524 defect, which the self-test replays.
    private const int DockContextLookBack = 3;

    private static IEnumerable<string> FindOffences(IReadOnlyList<string> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];

            if (!Regex.IsMatch(line, @"(new\s+DockKey\s*\(|new\s*\()\s*""[^""]+""\s*,"))
                continue;

            if (!HasDockContext(lines, i))
                continue;

            yield return $"{i + 1}  {line.Trim()}";
        }
    }

    private static bool HasDockContext(IReadOnlyList<string> lines, int index)
    {
        for (var i = index; i >= 0 && i > index - 1 - DockContextLookBack; i--)
        {
            if (lines[i].Contains("DockKey", StringComparison.Ordinal)
                || lines[i].Contains("keys.Add(", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    // The guard has to be shown saying NO, or a green run proves only that it ran (AGENTS.md → Evidence).
    // Both halves matter: the offender is the #2524 shape in both its forms, and the control is the
    // literal shape that made this guard over-match — a record table of resource KEY NAMES.
    [Fact]
    public void TheDetector_FlagsAHardcodedDockKey_AndLeavesAResourceKeyTableAlone()
    {
        string[] offender =
        [
            "        keys.Add(new DockKey(\"Закрити\", \"close\", Close));",
            "        keys.Add(",
            "            new(\"Закрити\", \"close\", Close));",
        ];

        Assert.Equal(2, FindOffences(offender).Count());

        string[] control =
        [
            "    private static readonly TierView[] Tiers =",
            "    [",
            "        new(\"free\", \"Pricing.Free.Name\", \"Pricing.Free.Note\", \"Pricing.Free.CapsAria\"),",
            "    ];",
        ];

        Assert.Empty(FindOffences(control));
    }

    private const string Explanation =
        "A dock key's label must come from a resource, not a literal — the dock is the one surface where a "
        + "hardcoded word sits directly beside a localized one, and the mismatch is invisible until the app "
        + "speaks a second language (#2524). Use Localizer[\"Detail.Close\"] and friends.\n";

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
