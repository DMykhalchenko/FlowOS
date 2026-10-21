// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

// Owner, 2026-10-21 («док переполнен, часть кнопок не видно из-за вытеснения»): on the boards a contextual dock holds at most three keys, and keys that do not fit are pushed off the
// edges of the pill and cannot be pressed. The LIMIT is the code's — `ShellDockState` refuses a dock with more, in Development and in every test, and logs it elsewhere — so it is held
// at the one place every surface passes through, and every test that opens a surface checks it. A surface that cannot yet meet it names itself in `OverLimitWaiver` with the task that
// will. This guard keeps that list honest: every waiver names a task, and the list may only SHRINK — a new surface does not get to join it by adding a string.
public sealed class DockKeyLimitGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // A waiver is a string «<surface> — #<task> …», written inline or as a const handed to OverLimitWaiver.
    private static readonly Regex Waiver = new(
        "(?:OverLimitWaiver\\s*:\\s*|\\w*Waiver\\s*=\\s*)\"(?<text>[^\"]+)\"", RegexOptions.Compiled);

    // The surfaces that are over the limit TODAY, each with the task that brings it under. Remove a row when its surface is by the boards; never add one — fix the surface instead.
    private static readonly string[] KnownOverLimit =
    [
        "EventDetail",   // #7960 — the keys by the boards (EventOwner, EventOwnerStarted, EventTeacher, EventStudent)
    ];

    private static IEnumerable<(string File, string Text)> Waivers()
    {
        var src = Path.Combine(RepoRoot, "src");
        foreach (var file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".razor") || f.EndsWith(".cs")) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
        {
            foreach (Match m in Waiver.Matches(File.ReadAllText(file)))
                yield return (Path.GetRelativePath(RepoRoot, file), m.Groups["text"].Value);
        }
    }

    [Fact]
    public void EveryWaiver_NamesItsSurfaceAndTheTaskThatRemovesIt()
    {
        var waivers = Waivers().Where(w => w.Text.Contains(" — ")).ToList();

        Assert.NotEmpty(waivers);   // the positive half: the pattern finds the one that exists, so «none found» elsewhere means none
        var unnamed = waivers.Where(w => !Regex.IsMatch(w.Text, @"#\d+")).Select(w => $"{w.File}: «{w.Text}»").ToList();
        Assert.True(unnamed.Count == 0, "A dock waiver must name the task that removes it («<surface> — #<task>»):\n" + string.Join("\n", unnamed));
    }

    [Fact]
    public void TheListOfOverLimitSurfaces_OnlyShrinks()
    {
        var surfaces = Waivers().Where(w => w.Text.Contains(" — ")).Select(w => w.Text.Split(" — ")[0].Trim()).Distinct().OrderBy(s => s).ToList();

        var added = surfaces.Except(KnownOverLimit).ToList();
        Assert.True(added.Count == 0, "A new surface is over the three-key limit of the dock: " + string.Join(", ", added)
            + " — bring it under the boards' limit instead of adding a waiver (owner, 2026-10-21).");

        var gone = KnownOverLimit.Except(surfaces).ToList();
        Assert.True(gone.Count == 0, "These surfaces no longer carry a waiver — remove them from KnownOverLimit so the list keeps saying what is true: " + string.Join(", ", gone));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
