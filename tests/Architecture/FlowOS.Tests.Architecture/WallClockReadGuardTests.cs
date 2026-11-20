using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

// #8541 (epic #8540). A test or a component that reads the wall clock directly passes today and fails when the
// clock moves — the same defect was fixed one test at a time at least nine times (#4591, #5673, #5681, #5701,
// #8299, #8322, #8330, #8535, #3075). Measured under libfaketime on the Component suite: green at today's hours,
// 2 red at 2026-12-01, 4 at 2027-06-15, 56 at 2027-03-28 00:30Z.
//
// There are far too many reads to ban at once, so this is a ratchet: WallClockReadBaseline.txt records how many
// direct DateTime(Offset).UtcNow/Now/Today reads each file has now. A file may not gain one, a new file may not
// start with one, and a file that lost some must say so in the baseline — otherwise a cleanup in one place
// could be spent on a new read in another and nothing would notice. Inject TimeProvider (FakeTimeProvider in a
// test) or StudioTime instead. To lower the baseline after a cleanup, or to see the fresh numbers:
//   FLOWOS_UPDATE_CLOCK_BASELINE=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter WallClockRead
// The update refuses to RAISE a count: that is a decision to make in review, by editing the file by hand.
public sealed class WallClockReadGuardTests
{
    private const string BaselineFile = "WallClockReadBaseline.txt";
    private const string UpdateVariable = "FLOWOS_UPDATE_CLOCK_BASELINE";

    private static readonly string RepoRoot = FindRepoRoot();
    private const string DetectorFile = "WallClockReadDetector.txt";
    private static readonly string[] ScannedRoots = ["src", "tests"];

    // The pattern and the exempt files live in WallClockReadDetector.txt, shared with the pre-commit check (#9702),
    // so the hook and this test cannot drift apart. The guard names the banned call in its own text, and the
    // detector's probe plants one on purpose — that is why the guard file is exempt.
    private static readonly string[] DetectorLines = File.ReadAllLines(DetectorPath())
        .Where(l => l.Length > 0 && !l.StartsWith('#'))
        .ToArray();

    private static readonly string[] ExemptFiles = DetectorValues("exempt");

    // Which files count is the detector file's mask too (flowos-ops#2888): the same `scope` / `skip` regexes are read by
    // the pre-commit script and the author-time rule, so the three cannot disagree about a path.
    private static readonly Regex Scope = new(DetectorValues("scope").Single(), RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex[] Skips = DetectorValues("skip")
        .Select(v => new Regex(v, RegexOptions.Compiled | RegexOptions.CultureInvariant))
        .ToArray();

    private static bool InScope(string relative) => Scope.IsMatch(relative) && !Skips.Any(r => r.IsMatch(relative));

    private static readonly Regex DirectRead = new(
        DetectorValues("pattern").Single(),
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    [Fact]
    public void NoFileGainsADirectWallClockRead()
    {
        var baseline = ReadBaseline();
        var current = Measure(RepoRoot);

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            var raised = current.Where(kv => kv.Value > baseline.GetValueOrDefault(kv.Key)).Select(kv => kv.Key).ToList();
            Assert.True(
                baseline.Count == 0 || raised.Count == 0,
                $"[TIME-003] {UpdateVariable}=1 only lowers the baseline. These files gained reads — fix them or, if the read is "
                + "deliberate, edit the baseline by hand so the review sees it:\n  " + string.Join("\n  ", raised));
            File.WriteAllText(BaselinePath(), Render(current), new UTF8Encoding(false));
            return;
        }

        var gained = current
            .Where(kv => kv.Value > baseline.GetValueOrDefault(kv.Key))
            .Select(kv => $"{kv.Key}: {baseline.GetValueOrDefault(kv.Key)} -> {kv.Value}")
            .ToList();

        Assert.True(
            gained.Count == 0,
            "[TIME-003] These files read DateTime/DateTimeOffset .UtcNow/.Now/.Today directly, more than the baseline allows "
            + "(a test that does this passes today and fails when the clock moves — see epic #8540):\n  "
            + string.Join("\n  ", gained)
            + "\nRemediation: inject TimeProvider (use FakeTimeProvider in a test) or StudioTime for studio-local time.");
    }

    [Fact]
    public void TheBaselineIsLoweredWhenAFileLosesReads()
    {
        // The update run rewrites the baseline in the sibling test; reporting the old one as stale in the same run would make the documented command exit red.
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1") return;

        var baseline = ReadBaseline();
        var current = Measure(RepoRoot);

        var stale = baseline
            .Where(kv => current.GetValueOrDefault(kv.Key) < kv.Value)
            .Select(kv => $"{kv.Key}: baseline {kv.Value}, now {current.GetValueOrDefault(kv.Key)}")
            .ToList();

        Assert.True(
            stale.Count == 0,
            $"[TIME-004] The baseline is higher than the code — a file lost direct clock reads. Lower it so the room is not spent "
            + $"on a new read elsewhere: {UpdateVariable}=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter WallClockRead\n  "
            + string.Join("\n  ", stale));
    }

    // A guard that can only pass has not been shown to answer "no".
    [Theory]
    [InlineData("var t = DateTimeOffset.UtcNow;", 1)]
    [InlineData("var t = DateTime.Now; var u = DateTime.UtcNow;", 2)]
    [InlineData("var d = DateTime . Today;", 1)]
    [InlineData("var t = timeProvider.GetUtcNow();", 0)]
    [InlineData("// DateTime.UtcNow in a comment", 0)]
    [InlineData("var t = MyDateTime.UtcNow;", 0)]
    public void TheDetectorCountsARealReadAndNothingElse(string source, int expected) =>
        Assert.Equal(expected, CountReads(source));

    [Fact]
    public void ThePlantedOffenderIsReportedAsGained()
    {
        var root = Path.Combine(Path.GetTempPath(), "wallclock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "src"));
        try
        {
            File.WriteAllText(Path.Combine(root, "src", "Planted.cs"), "var t = DateTimeOffset.UtcNow;");

            var measured = Measure(root);

            Assert.Equal(1, measured["src/Planted.cs"]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // #9702: the pre-commit scan and this test read one detector file and one baseline file; this proves they also
    // reach the same verdict on the same planted file, once over the baseline and once at it.
    [Theory]
    [InlineData(1, 2, true)]
    [InlineData(2, 2, false)]
    [InlineData(0, 2, true)]
    public void ThePreCommitScanAgreesWithTheTestOnAPlantedFile(int baselineCount, int plantedReads, bool expectGained)
    {
        var root = Path.Combine(Path.GetTempPath(), "wallclock-hook-" + Guid.NewGuid().ToString("N"));
        var architectureDir = Path.Combine(root, "tests", "Architecture", "FlowOS.Tests.Architecture");
        Directory.CreateDirectory(architectureDir);
        Directory.CreateDirectory(Path.Combine(root, "src"));
        try
        {
            File.Copy(DetectorPath(), Path.Combine(architectureDir, DetectorFile));
            File.WriteAllText(
                Path.Combine(architectureDir, BaselineFile),
                baselineCount == 0 ? "# empty\n" : $"src/Planted.cs\t{baselineCount}\n");
            var reads = string.Concat(Enumerable.Repeat("var t = DateTimeOffset.UtcNow;\n", plantedReads));
            File.WriteAllText(
                Path.Combine(root, "src", "Planted.cs"),
                reads + "// DateTime.UtcNow in a comment\nvar u = MyDateTime.UtcNow;\n");

            var measured = Measure(root).GetValueOrDefault("src/Planted.cs");
            var testGained = measured > baselineCount;

            var start = new System.Diagnostics.ProcessStartInfo("pwsh")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var arg in new[]
            {
                "-NoProfile", "-File", Path.Combine(RepoRoot, "scripts", "tooling", "wall-clock-read-check.ps1"),
                "-RepoRoot", root, "-Path", "src/Planted.cs",
            })
            {
                start.ArgumentList.Add(arg);
            }

            using var process = System.Diagnostics.Process.Start(start)!;
            var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
            process.WaitForExit();
            var hookGained = process.ExitCode == 2;

            Assert.Equal(expectGained, testGained);
            Assert.True(expectGained == hookGained, $"The test says gained={testGained}, the pre-commit scan exited {process.ExitCode}:\n{output}");
            if (expectGained) Assert.Contains("TimeProvider", output);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // The detector file carries its own fixtures (`sample: <path> <in|out>`); the pre-commit script and the author-time
    // rule check the same lines with their own regex engines, which is how three implementations are proven to agree.
    [Fact]
    public void TheMaskClassifiesItsOwnSamples()
    {
        var samples = DetectorValues("sample");
        Assert.NotEmpty(samples);

        var wrong = samples
            .Select(v => v.Split(' '))
            .Where(p => InScope(p[0]) != (p[1] == "in"))
            .Select(p => $"{p[0]} expected {p[1]}")
            .ToList();

        Assert.True(wrong.Count == 0, "[TIME-006] The scope/skip mask disagrees with its samples:\n  " + string.Join("\n  ", wrong));
    }

    [Fact]
    public void TheTreesAreActuallyWalked()
    {
        var current = Measure(RepoRoot);

        Assert.True(
            current.Count > 100,
            $"[TIME-005] Only {current.Count} files with a direct clock read were found — the walk is broken.");
    }

    private static int CountReads(string source) =>
        source
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            .Sum(line => DirectRead.Matches(line).Count);

    private static SortedDictionary<string, int> Measure(string repoRoot)
    {
        var result = new SortedDictionary<string, int>(StringComparer.Ordinal);

        foreach (var top in ScannedRoots)
        {
            var dir = Path.Combine(repoRoot, top);
            if (!Directory.Exists(dir)) continue;

            foreach (var path in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(repoRoot, path).Replace('\\', '/');
                if (!InScope(relative)) continue;
                if (ExemptFiles.Contains(relative)) continue;

                var count = CountReads(File.ReadAllText(path));
                if (count > 0) result[relative] = count;
            }
        }

        return result;
    }

    private static string[] DetectorValues(string key) =>
        DetectorLines
            .Where(l => l.StartsWith(key + ": ", StringComparison.Ordinal))
            .Select(l => l[(key.Length + 2)..])
            .ToArray();

    private static string DetectorPath() =>
        Path.Combine(RepoRoot, "tests", "Architecture", "FlowOS.Tests.Architecture", DetectorFile);

    private static string BaselinePath() =>
        Path.Combine(RepoRoot, "tests", "Architecture", "FlowOS.Tests.Architecture", BaselineFile);

    // A missing file is an empty baseline: the first FLOWOS_UPDATE_CLOCK_BASELINE=1 run writes it.
    private static Dictionary<string, int> ReadBaseline() =>
        !File.Exists(BaselinePath()) ? [] : File.ReadAllLines(BaselinePath())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('\t'))
            .ToDictionary(p => p[0], p => int.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture), StringComparer.Ordinal);

    private static string Render(SortedDictionary<string, int> counts)
    {
        var sb = new StringBuilder();
        sb.Append("# Direct DateTime/DateTimeOffset .UtcNow/.Now/.Today reads per file — a ratchet, see WallClockReadGuardTests (#8541).\n");
        sb.Append("# path<TAB>count. Only ever lowered; regenerate with FLOWOS_UPDATE_CLOCK_BASELINE=1.\n");
        foreach (var (path, count) in counts)
            sb.Append(path).Append('\t').Append(count.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        return sb.ToString();
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
