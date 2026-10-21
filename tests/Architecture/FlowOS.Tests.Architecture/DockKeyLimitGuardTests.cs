// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

// Owner, 2026-10-21 («док переполнен, часть кнопок не видно из-за вытеснения»; and again 21:39 on staging: «Предохранитель дока не держит»): on the boards a contextual dock holds at most three
// keys, and keys the pill cannot fit are pushed off its edges and cannot be pressed. The LIMIT is the code's — `ShellDockState` refuses a dock with more, in Development and in every test, and logs it
// elsewhere — so it is held at the one place every surface passes through, and every test that opens a surface checks it. There is NO exemption: a first version let a surface name itself in an
// `OverLimitWaiver` with a task that would fix it, and that is how EventDetail kept FIVE keys while the guard stayed green. This test keeps the exemption from coming back — in any spelling — and
// keeps the sideways scroll that would hide an over-wide dock from being added to the pill.
public sealed class DockKeyLimitGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Src(params string[] path) => File.ReadAllText(Path.Combine([RepoRoot, "src", .. path]));

    [Fact]
    public void NoSurfaceCanNameItselfOverTheLimit()
    {
        var offenders = Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".razor") || f.EndsWith(".cs")) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"OverLimit|\w*Waiver\s*[:=]"))
            .Select(f => Path.GetRelativePath(RepoRoot, f))
            .ToList();

        Assert.True(offenders.Count == 0, "A dock exemption has come back — the limit of three keys has none (owner, 2026-10-21): " + string.Join(", ", offenders));
    }

    [Fact]
    public void TheLimitIsEnforcedWhereEverySurfacePassesThrough_AndTheThreeEntryPointsAskIt()
    {
        var state = Src("Web", "FlowOS.Web", "Components", "ShellDockState.cs");

        // The positive halves: the limit exists and is thrown in strict mode, and Enter, EnterOver and Replace all ask it (the one that did not, Replace, was the hole in the first version).
        Assert.Contains("dock.too_many_keys", state);
        Assert.Equal(3, Regex.Matches(state, @"EnforceKeyLimit\(context\);").Count);
    }

    [Fact]
    public void ThePillDoesNotScrollSideways_AKeyThatDoesNotFitIsNotHiddenBehindAScroll()
    {
        var css = Regex.Replace(Src("Web", "FlowOS.Web", "Components", "Shared", "FlowDock.razor.css"), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        var pill = Regex.Match(css, @"\.dock\s*\{[^}]*\}", RegexOptions.Singleline);

        Assert.True(pill.Success);                       // the positive half: the pill's rule is found, so «no scroll» means something
        Assert.DoesNotMatch(@"overflow-x\s*:\s*(auto|scroll)", pill.Value);
    }

    // «Ще» is a temporary stopgap (owner 2026-10-21, 22:48): it is on NO board. These are the screens that still have it, each with the task that removes it (#8251, deadline 24.10); the list can only
    // SHRINK — a new screen with «Ще» is red, because that is the exemption that was removed coming back under another name.
    private static readonly string[] ScreensWithMore =
    [
        "ClientDetail.razor",
        "EventDetail.razor",
        "SlotDetail.razor",
        "StudentDetail.razor",
    ];

    private static IEnumerable<string> FilesCallingCap() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Components"), "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && File.ReadAllText(f).Contains("DockKeyLimit.Cap("))
            .Select(Path.GetFileName)!;

    [Fact]
    public void TheListOfScreensWithMore_OnlyShrinks()
    {
        var calling = FilesCallingCap().Distinct().OrderBy(f => f).ToList();

        var added = calling.Except(ScreensWithMore).ToList();
        Assert.True(added.Count == 0, "A new screen puts its dock keys behind «Ще», which is on no board and is being removed (#8251): " + string.Join(", ", added)
            + " — draw the three keys the board gives it instead (owner, 2026-10-21).");

        var gone = ScreensWithMore.Except(calling).ToList();
        Assert.True(gone.Count == 0, "These screens no longer use «Ще» — remove them from ScreensWithMore so the list keeps saying what is true: " + string.Join(", ", gone));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (FlowOS.sln) not found.");
    }
}
