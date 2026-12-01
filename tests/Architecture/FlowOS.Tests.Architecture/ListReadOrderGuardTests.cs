// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

// #11449. A query that returns a list and states no order returns whatever the database returns: today the order of the heap,
// tomorrow another one after a vacuum, an index or a plan change. #11448 (the event list of a manual booking, incomplete and out
// of order) was the first sighting; docs/ui/redesign/list-order-audit.md is the sweep, and found 221 of 369 `ToListAsync` reads
// without an `OrderBy` in their statement. Most are not lists a person reads (a worker's batch, an existence check, a set a
// handler folds into a dictionary), so this is a ratchet and not a ban: ListReadOrderBaseline.txt records how many such reads each
// file has now. A file may not gain one, a new file may not start with one, and a file that lost some must say so in the baseline,
// or a cleanup in one place could be spent on a new read in another and nothing would notice.
//
// What satisfies the guard: an `OrderBy`/`ThenBy` (either direction) anywhere in the statement that ends in `ToListAsync` /
// `ToArrayAsync`, or the marker `order-free:` with the reason in a comment inside that statement — «a set the caller folds»,
// «a worker's batch», «a single tenant's rows read for a count». An order on the primary key counts: it states an order, and
// whether it is the order the person reads is the audit's question, not this guard's.
//
// Two things the detector is lenient about, on purpose: an `OrderBy` inside a nested lambda of the statement (a projection sorting its
// own children) satisfies it, so read the chain and not only the guard; and a query composed in a variable counts as ordered when an
// `OrderBy`/`ThenBy`/`orderby` was assigned to that same variable earlier in the same member (`q = q.OrderBy(...)`), so `ToListAsync` on `q`
// needs no marker.
//
// To lower the baseline after a cleanup, or to see the fresh numbers:
//   FLOWOS_UPDATE_LIST_ORDER_BASELINE=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter ListReadOrder
// The update refuses to RAISE a count: that is a decision to make in review, by editing the file by hand.
public sealed class ListReadOrderGuardTests
{
    private const string BaselineFile = "ListReadOrderBaseline.txt";
    private const string UpdateVariable = "FLOWOS_UPDATE_LIST_ORDER_BASELINE";
    private const string Marker = "order-free:";

    private static readonly string RepoRoot = FindRepoRoot();

    // The reads a person's list comes from: the repositories and readers of the modules, and the Web layer's clients and feed sources.
    private static readonly string[] ScannedRoots = ["src/Modules", "src/Web"];

    private static readonly Regex Read = new(@"\.\s*To(List|Array)Async\s*\(", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Ordered = new(@"\.\s*(OrderBy|OrderByDescending|ThenBy|ThenByDescending)\s*\(|\borderby\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // `q.ToListAsync(` where `q` is a name: the order may have been put on it in an earlier statement of the same method.
    private static readonly Regex NamedQueryRead = new(@"(?<![\w.])(?<name>[A-Za-z_]\w*)\s*\.\s*To(List|Array)Async\s*\($", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex MemberStart = new(@"\n[ \t]*(public|private|internal|protected)\b[^\n;]*\(", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    [Fact]
    public void NoFileGainsAListReadWithoutAnOrder()
    {
        var baseline = ReadBaseline();
        var current = Measure(RepoRoot);

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            var raised = current.Where(kv => kv.Value > baseline.GetValueOrDefault(kv.Key)).Select(kv => kv.Key).ToList();
            Assert.True(
                baseline.Count == 0 || raised.Count == 0,
                $"[ORDER-001] {UpdateVariable}=1 only lowers the baseline. These files gained reads — state an order or, if the read is "
                + "not a list a person reads, mark it, or edit the baseline by hand so the review sees it:\n  " + string.Join("\n  ", raised));
            File.WriteAllText(BaselinePath(), Render(current), new UTF8Encoding(false));
            return;
        }

        var gained = current
            .Where(kv => kv.Value > baseline.GetValueOrDefault(kv.Key))
            .Select(kv => $"{kv.Key}: {baseline.GetValueOrDefault(kv.Key)} -> {kv.Value}")
            .ToList();

        Assert.True(
            gained.Count == 0,
            "[ORDER-001] These files read a list (ToListAsync/ToArrayAsync) with no OrderBy in the statement, more than the baseline allows. "
            + "A query without an order returns whatever the database returns (#11448, docs/ui/redesign/list-order-audit.md):\n  "
            + string.Join("\n  ", gained)
            + "\nRemediation: .OrderBy(<the key the person reads>).ThenBy(x => x.Id) before Skip/Take and ToListAsync; or, when the rows "
            + $"are not a list a person reads, a comment `// {Marker} <why>` inside the statement.");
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
            "[ORDER-002] The baseline is higher than the code — a file lost unordered list reads. Lower it so the room is not spent "
            + $"on a new read elsewhere: {UpdateVariable}=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter ListReadOrder\n  "
            + string.Join("\n  ", stale));
    }

    // A guard that can only pass has not been shown to answer "no".
    [Theory]
    [InlineData("return await _db.Items.Where(x => x.A).ToListAsync(ct);", 1)]
    [InlineData("return await _db.Items.Where(x => x.A).OrderBy(x => x.Name).ToListAsync(ct);", 0)]
    [InlineData("return await _db.Items.OrderByDescending(x => x.At).ThenBy(x => x.Id).Skip(1).Take(2).ToListAsync(ct);", 0)]
    [InlineData("return await _db.Items.OrderBy(x => x.Id).Select(x => new { x.Id }).ToListAsync(ct);", 0)]
    [InlineData("var a = _db.Items.OrderBy(x => x.Id).Count();\nvar b = await _db.Items.ToListAsync(ct);", 1)]
    [InlineData("var a = await _db.Items.ToListAsync(ct);\nvar b = await _db.Others.ToArrayAsync(ct);", 2)]
    [InlineData("// order-free: a worker's batch\nreturn await _db.Items.Where(x => x.A).ToListAsync(ct);", 0)]
    [InlineData("return await _db.Items.Where(x => x.A)\n    // order-free: folded into a set by the caller\n    .ToListAsync(ct);", 0)]
    [InlineData("return await _db.Items.Where(x => x.A).ToListAsync(ct); // orderly, not marked", 1)]
    [InlineData("var x = list.OrderBy(i => i).ToList();", 0)]
    [InlineData("return await _db.Items\n    .Where(x => x.A)\n    .ToListAsync(ct);", 1)]
    [InlineData("public async Task<List<X>> All(CancellationToken ct)\n{\n    var q = _db.Items.Where(x => x.A);\n    q = q.OrderBy(x => x.Name).ThenBy(x => x.Id);\n    return await q.ToListAsync(ct);\n}", 0)]
    [InlineData("public async Task<List<X>> All(CancellationToken ct)\n{\n    var q = _db.Items.Where(x => x.A).OrderBy(x => x.Id);\n    return await q.ToListAsync(ct);\n}", 0)]
    [InlineData("public async Task<List<X>> All(CancellationToken ct)\n{\n    var q = _db.Items.Where(x => x.A);\n    return await q.ToListAsync(ct);\n}", 1)]
    [InlineData("public async Task<List<X>> A(CancellationToken ct)\n{\n    var q = _db.Items.OrderBy(x => x.Id);\n    return await q.ToListAsync(ct);\n}\npublic async Task<List<X>> B(CancellationToken ct)\n{\n    var q = _db.Items.Where(x => x.A);\n    return await q.ToListAsync(ct);\n}", 1)]
    [InlineData("public async Task<List<X>> All(CancellationToken ct)\n{\n    var q = _db.Items.OrderBy(x => x.Id);\n    var other = _db.Others.Where(x => x.A);\n    return await other.ToListAsync(ct);\n}", 1)]
    [InlineData("var items = await (from x in _db.Items orderby x.Name select x).ToListAsync(ct);", 0)]
    [InlineData("return await _db.Items.Select(x => new { Kids = x.Kids.OrderBy(k => k.N) }).ToListAsync(ct);", 0)]
    public void TheDetectorCountsAnUnorderedReadAndNothingElse(string source, int expected) =>
        Assert.Equal(expected, CountUnordered(source));

    [Fact]
    public void ThePlantedOffenderIsReportedAsGained()
    {
        var root = Path.Combine(Path.GetTempPath(), "listorder-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "src", "Modules", "M", "M.Infrastructure"));
        try
        {
            File.WriteAllText(
                Path.Combine(root, "src", "Modules", "M", "M.Infrastructure", "PlantedRepository.cs"),
                "public async Task<List<X>> All(CancellationToken ct) => await _db.Xs.ToListAsync(ct);");

            var measured = Measure(root);

            Assert.Equal(1, measured["src/Modules/M/M.Infrastructure/PlantedRepository.cs"]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TheTreesAreActuallyWalked()
    {
        var current = Measure(RepoRoot);

        Assert.True(
            current.Count > 20,
            $"[ORDER-003] Only {current.Count} files with an unordered list read were found — the walk is broken.");
    }

    // The statement of a read runs from the previous `;` — or a line that is only a brace — to the read itself, so a comment
    // above or inside the chain belongs to it, and an OrderBy in an earlier statement does not.
    private static int CountUnordered(string source)
    {
        var count = 0;
        foreach (Match read in Read.Matches(source))
        {
            var start = StatementStart(source, read.Index);
            var statement = source[start..(read.Index + read.Length)];
            if (Ordered.IsMatch(statement) || statement.Contains(Marker, StringComparison.Ordinal))
                continue;
            if (OrderedEarlierInTheMember(source, start, statement))
                continue;
            count++;
        }

        return count;
    }

    // `return await q.ToListAsync(ct);` — look for `q = ....OrderBy(...)` between the start of the member and this statement.
    private static bool OrderedEarlierInTheMember(string source, int statementStart, string statement)
    {
        var named = NamedQueryRead.Match(statement.TrimEnd());
        if (!named.Success) return false;

        var before = source[..statementStart];
        var member = MemberStart.Matches(before).LastOrDefault();
        var scope = member is null ? before : before[member.Index..];
        var name = Regex.Escape(named.Groups["name"].Value);
        return Regex.IsMatch(
            scope,
            $@"(?<![\w.]){name}\s*=[^;]*(\.\s*(OrderBy|OrderByDescending|ThenBy|ThenByDescending)\s*\(|\borderby\b)",
            RegexOptions.CultureInvariant);
    }

    private static int StatementStart(string source, int readIndex)
    {
        var semicolon = source.LastIndexOf(';', readIndex);
        var floor = semicolon + 1;
        var brace = floor;
        var lineStart = source.LastIndexOf('\n', Math.Max(0, readIndex - 1));
        while (lineStart >= floor)
        {
            var previousStart = source.LastIndexOf('\n', Math.Max(0, lineStart - 1));
            var line = source[(previousStart + 1)..lineStart].Trim();
            if (line is "{" or "}")
            {
                brace = lineStart;
                break;
            }

            if (previousStart < 0 || previousStart < floor) break;
            lineStart = previousStart;
        }

        return Math.Max(floor, brace);
    }

    private static SortedDictionary<string, int> Measure(string repoRoot)
    {
        var result = new SortedDictionary<string, int>(StringComparer.Ordinal);

        foreach (var top in ScannedRoots)
        {
            var dir = Path.Combine(repoRoot, top.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(dir)) continue;

            foreach (var path in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(repoRoot, path).Replace('\\', '/');
                if (!InScope(relative)) continue;

                var count = CountUnordered(File.ReadAllText(path));
                if (count > 0) result[relative] = count;
            }
        }

        return result;
    }

    // Reads in the infrastructure of a module and in the Web layer. Migrations and seeding read what they wrote; obj and bin are build output.
    private static bool InScope(string relative) =>
        (relative.StartsWith("src/Web/", StringComparison.Ordinal) || relative.Contains(".Infrastructure/", StringComparison.Ordinal))
        && !relative.Contains("/Migrations/", StringComparison.Ordinal)
        && !relative.Contains("/Seeding/", StringComparison.Ordinal)
        && !relative.Contains("/obj/", StringComparison.Ordinal)
        && !relative.Contains("/bin/", StringComparison.Ordinal);

    private static string BaselinePath() =>
        Path.Combine(RepoRoot, "tests", "Architecture", "FlowOS.Tests.Architecture", BaselineFile);

    // A missing file is an empty baseline: the first FLOWOS_UPDATE_LIST_ORDER_BASELINE=1 run writes it.
    private static Dictionary<string, int> ReadBaseline() =>
        !File.Exists(BaselinePath()) ? [] : File.ReadAllLines(BaselinePath())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('\t'))
            .ToDictionary(p => p[0], p => int.Parse(p[1], CultureInfo.InvariantCulture), StringComparer.Ordinal);

    private static string Render(SortedDictionary<string, int> counts)
    {
        var sb = new StringBuilder();
        sb.Append("# List reads (ToListAsync/ToArrayAsync) with no OrderBy in their statement, per file — a ratchet, see ListReadOrderGuardTests (#11449).\n");
        sb.Append("# path<TAB>count. Only ever lowered; regenerate with FLOWOS_UPDATE_LIST_ORDER_BASELINE=1. The audit that classifies them: docs/ui/redesign/list-order-audit.md.\n");
        foreach (var (path, count) in counts)
            sb.Append(path).Append('\t').Append(count.ToString(CultureInfo.InvariantCulture)).Append('\n');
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
