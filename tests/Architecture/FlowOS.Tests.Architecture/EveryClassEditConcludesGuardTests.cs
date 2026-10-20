// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture;

// #8129 — the booked are told of a change of time, place or price by ONE event, ClassTermsChanged, which ScheduleSlot raises only when the edit ends with
// ConcludeEdit(now). UpdateTimeRange and UpdateDetails capture the baseline but raise nothing themselves, so a caller that edits a class and forgets ConcludeEdit
// changes what people agreed to and tells nobody — the silent hole this Task exists to close, and one the compiler cannot see. Today the only edit path is
// UpdateScheduleSlotHandler; the series edit (E3) and any calendar drag will add callers, and this is what fails the build for the one that forgets.
//
// The check is per FILE (a caller and its ConcludeEdit live in one method of one file today) and keyed on the file mentioning ScheduleSlot, because UpdateDetails also
// exists on Shop and Memberships aggregates that have nothing to announce. The instrument carries its own control below: a sample that edits without concluding must
// be reported, and one that concludes must not, so a guard that scans nothing cannot pass for one that found nothing.
public sealed class EveryClassEditConcludesGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void EveryCallerThatEditsAScheduleSlot_AlsoConcludesTheEdit()
    {
        var sources = SourceFiles().Select(file => (Path: Path.GetRelativePath(RepoRoot, file).Replace('\\', '/'), Text: File.ReadAllText(file))).ToList();

        var offenders = Violations(sources);

        Assert.True(
            offenders.Count == 0,
            "These files edit a ScheduleSlot (UpdateTimeRange / UpdateDetails) but never call ConcludeEdit, so a change of time, place or price would tell the booked nothing (#8129):\n  "
            + string.Join("\n  ", offenders));
    }

    [Fact]
    public void TheGuardIsLive_ItReportsAnEditThatDoesNotConclude_AndAcceptsOneThatDoes()
    {
        var forgets = ("Fake/Forgets.cs", "ScheduleSlot slot = repo.Find(); slot.UpdateTimeRange(range, now); slot.UpdateDetails(a, b); await repo.SaveChangesAsync();");
        var concludes = ("Fake/Concludes.cs", "ScheduleSlot slot = repo.Find(); slot.UpdateDetails(a, b); slot.ConcludeEdit(now); await repo.SaveChangesAsync();");
        var otherAggregate = ("Fake/Shop.cs", "product.UpdateDetails(name, price);");

        Assert.Equal(["Fake/Forgets.cs"], Violations([forgets, concludes, otherAggregate]));
    }

    private static IReadOnlyList<string> Violations(IEnumerable<(string Path, string Text)> sources) =>
        [.. sources
            .Where(s => s.Text.Contains("ScheduleSlot", StringComparison.Ordinal)
                && (s.Text.Contains(".UpdateTimeRange(", StringComparison.Ordinal) || s.Text.Contains(".UpdateDetails(", StringComparison.Ordinal))
                && !s.Text.Contains(".ConcludeEdit(", StringComparison.Ordinal))
            .Select(s => s.Path)
            .Order(StringComparer.Ordinal)];

    // The aggregate itself defines the methods and may call one from another; everything else under src/ is a caller.
    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && Path.GetFileName(f) != "ScheduleSlot.cs");

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
