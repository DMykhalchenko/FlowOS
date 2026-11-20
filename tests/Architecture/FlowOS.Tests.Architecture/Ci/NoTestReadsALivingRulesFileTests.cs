// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Ci;

/// <summary>
/// Guard for the CI change scope `none` (flowos-ops#2878). A pull request that changes only the living
/// instruction files (`.claude/rules/learned-*.md`, flowos-ops#2875) runs `dev.ps1 ci` at scope `none`,
/// which skips the build and EVERY test suite (scripts/tooling/ci-scope.ps1). That is sound only while no
/// test reads such a file: an agent reads them at session start, never code. A test that needs one must
/// not be left where a change to it cannot reach it — move the file out of the living layer instead.
/// </summary>
public sealed class NoTestReadsALivingRulesFileTests
{
    // A string literal that names the living layer: a path with `.claude/rules`, the two segments passed
    // separately to Path.Combine, or a `learned-` file name. Matched on code lines only.
    private static readonly Regex LivingRulesLiteral = new(
        """"\.claude(?:"|/|\\)+(?:\s*,\s*")?rules|"learned-|/learned-[\w.-]*\.md|\\learned-[\w.-]*\.md"""",
        RegexOptions.Compiled);

    [Fact]
    public void NoTestNamesALivingRulesFile()
    {
        var root = FindRepoRoot();
        var self = nameof(NoTestReadsALivingRulesFileTests) + ".cs";
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "tests"), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("/obj/") || relative.Contains("/bin/") || relative.EndsWith(self, StringComparison.Ordinal))
                continue;

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].TrimStart();
                if (line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith('*') || line.StartsWith("/*", StringComparison.Ordinal))
                    continue;

                if (LivingRulesLiteral.IsMatch(line))
                    offenders.Add($"{relative}:{i + 1}  {line.Trim()}");
            }
        }

        Assert.True(offenders.Count == 0,
            "A test names a living-rules file. A pull request that changes only `.claude/rules/learned-*.md` runs CI at "
            + "scope `none`, which skips every test, so a change to that file could not fail it "
            + $"(scripts/tooling/ci-scope.ps1):{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TheGuardCanSayNo()
    {
        // Control: an instrument that never answers "no" proves nothing (AGENTS.md → Evidence).
        Assert.Matches(LivingRulesLiteral, "var p = Path.Combine(root, \".claude\", \"rules\", \"learned-gotchas.md\");");
        Assert.Matches(LivingRulesLiteral, "File.ReadAllText(\"/r/.claude/rules/learned-gotchas.md\")");
        Assert.DoesNotMatch(LivingRulesLiteral, "var p = Path.Combine(root, \".claude\", \"skills\", \"verify\");");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
