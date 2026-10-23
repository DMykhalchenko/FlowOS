// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Ci;

/// <summary>
/// Guard for the CI change scope (flowos-ops#2537, A1). A pull request that changes only documentation
/// and process files runs `dev.ps1 ci` at scope `light`, which skips every `FlowOS.Tests.Integration.*`
/// test and the Release publish check (scripts/tooling/ci-scope.ps1). That is sound only while no
/// integration test reads a path that scope lets through unchecked — `docs/`, `.claude/`, the root
/// markdown files, `.github/`. The Architecture and Component suites do read those paths, and they are
/// NOT skipped; this guard keeps the skipped half honest. An integration test that needs a documentation
/// file must be moved to a suite that runs at every scope, not left where a docs-only change cannot
/// reach it.
/// </summary>
public sealed class LightCiScopeSkippedSuitesDoNotReadDocumentationTests
{
    // A string literal that names a path the light scope lets through. Matched on code lines only:
    // a comment that mentions AGENTS.md reads nothing.
    private static readonly Regex LightPathLiteral = new(
        """"(?:"|/|\\)(?:docs|\.claude|\.github)(?:"|/|\\)|"(?:AGENTS|CLAUDE|README|CONTRIBUTING|DCO)\.md"|"(?:docs|\.claude|\.github)"""",
        RegexOptions.Compiled);

    [Fact]
    public void NoIntegrationTestNamesADocumentationPath()
    {
        var root = FindRepoRoot();
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "tests", "Integration"), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("/obj/") || relative.Contains("/bin/"))
                continue;

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].TrimStart();
                if (line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith('*') || line.StartsWith("/*", StringComparison.Ordinal))
                    continue;

                if (LightPathLiteral.IsMatch(line))
                    offenders.Add($"{relative}:{i + 1}  {line.Trim()}");
            }
        }

        Assert.True(offenders.Count == 0,
            "An integration test names a documentation path. A docs-only pull request runs CI at scope `light`, "
            + "which skips every FlowOS.Tests.Integration.* test, so a change to that file could not fail it "
            + "(scripts/tooling/ci-scope.ps1). Move the check to a suite that runs at every scope "
            + $"(Architecture or Component):{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void EveryIntegrationTestNamespaceIsUnderTheFilteredPrefix()
    {
        // dev.ps1 skips by `FullyQualifiedName!~FlowOS.Tests.Integration.`. A test that lived under another
        // namespace would NOT be skipped — harmless — but a guard test above that scans tests/Integration
        // would then be guarding a set the filter does not describe. Keep the two the same set.
        var root = FindRepoRoot();
        var strays = new List<string>();

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "tests", "Integration"), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("/obj/") || relative.Contains("/bin/"))
                continue;

            var declared = File.ReadLines(file).FirstOrDefault(l => l.StartsWith("namespace ", StringComparison.Ordinal));
            if (declared is not null && !declared.StartsWith("namespace FlowOS.Tests.Integration.", StringComparison.Ordinal))
                strays.Add($"{relative}: {declared.Trim()}");
        }

        Assert.True(strays.Count == 0,
            $"Files under tests/Integration declare a namespace outside FlowOS.Tests.Integration.* :{Environment.NewLine}{string.Join(Environment.NewLine, strays)}");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
