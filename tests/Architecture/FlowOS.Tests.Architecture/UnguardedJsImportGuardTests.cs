// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

// #8103. A JS module imported with `JS.InvokeAsync<IJSObjectReference>("import", ...)` raises a JSException when the versioned asset is gone after a deploy or
// the network drops; unguarded, it escapes OnAfterRenderAsync or an event handler, ends the circuit and reaches the prod error alert as an S2 (flowos-ops#2451,
// #8021). `OptionalJsModule.ImportAsync` turns that into a warning and a null module. This is a ratchet while the sites are moved over, layer by layer:
// UnguardedJsImportBaseline.txt records how many direct imports each file has now. A file may not gain one, a new file may not start with one, and a file that
// lost some must say so in the baseline, so a cleanup in one place cannot be spent on a new import in another. What stays in the baseline is only a site that
// catches the failed import itself and degrades, and its line says why: a line with no reason after `#` fails the second test.
public sealed class UnguardedJsImportGuardTests
{
    private const string BaselineFile = "UnguardedJsImportBaseline.txt";

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly Regex DirectImport = new(@"InvokeAsync<IJSObjectReference>\s*\(\s*""import""", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    [Fact]
    public void NoFileHasMoreDirectJsImportsThanTheBaselineAllows_AndTheBaselineIsNotStale()
    {
        var baseline = ReadBaseline();
        var found = Count();
        var problems = new List<string>();

        foreach (var (file, count) in found)
        {
            var allowed = baseline.GetValueOrDefault(file);
            if (count > allowed)
                problems.Add($"{file}: {count} direct import(s), the baseline allows {allowed}. Use OptionalJsModule.ImportAsync(JS, \"<module>\", Logger).");
        }

        foreach (var (file, allowed) in baseline)
        {
            var count = found.GetValueOrDefault(file);
            if (count < allowed)
                problems.Add($"{file}: {count} direct import(s) left, the baseline says {allowed}. Lower it in {BaselineFile}.");
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void EveryLineOfTheBaselineStatesWhyTheImportStays()
    {
        var path = Path.Combine(RepoRoot, "tests", "Architecture", "FlowOS.Tests.Architecture", BaselineFile);
        var bare = File.ReadAllLines(path)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Where(l => !(l.Contains('#') && l[(l.IndexOf('#') + 1)..].Trim().Length >= 10))
            .ToList();

        Assert.True(bare.Count == 0, "A direct import stays only with a reason after `#`; convert it to OptionalJsModule otherwise:" + Environment.NewLine + string.Join(Environment.NewLine, bare));
    }

    [Fact]
    public void TheDetectorSeesADirectImport_AndNotAGuardedOne()
    {
        Assert.Matches(DirectImport, "_m ??= await JS.InvokeAsync<IJSObjectReference>(\"import\", path);");
        Assert.Matches(DirectImport, "await JS.InvokeAsync<IJSObjectReference>(\n            \"import\", path);");
        Assert.DoesNotMatch(DirectImport, "_m ??= await OptionalJsModule.ImportAsync(JS, \"share\", Logger);");
    }

    private static SortedDictionary<string, int> Count()
    {
        var result = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var root = Path.Combine(RepoRoot, "src", "Web");
        foreach (var path in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories).Where(p => p.EndsWith(".razor", StringComparison.Ordinal) || p.EndsWith(".cs", StringComparison.Ordinal)))
        {
            var relative = Path.GetRelativePath(RepoRoot, path).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal) || relative.EndsWith("/OptionalJsModule.cs", StringComparison.Ordinal))
                continue;

            var count = DirectImport.Matches(File.ReadAllText(path)).Count;
            if (count > 0)
                result[relative] = count;
        }

        return result;
    }

    private static Dictionary<string, int> ReadBaseline()
    {
        var path = Path.Combine(RepoRoot, "tests", "Architecture", "FlowOS.Tests.Architecture", BaselineFile);
        return File.ReadAllLines(path)
            .Select(l => l.Split('#')[0].Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToDictionary(p => p[0], p => int.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture), StringComparer.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
