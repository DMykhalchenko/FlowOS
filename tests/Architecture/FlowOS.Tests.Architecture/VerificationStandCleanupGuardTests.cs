// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture;

// #10061 — the cleanup is raw SQL that deletes by a marker. Two things must not drift: the tool must never
// name production as a target (a test tool that can reach prod data is the failure AGENTS.md → Production
// exists to prevent), and the SQL must select by the stand's own marker and nothing broader.
public class VerificationStandCleanupGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void CleanupScript_OffersLocalAndStagingOnly()
    {
        var script = File.ReadAllText(Path.Combine(RepoRoot, "scripts", "tooling", "verification-stand-cleanup.ps1"));

        var match = Regex.Match(script, @"ValidateSet\(([^)]*)\)");
        Assert.True(match.Success);
        var targets = Regex.Matches(match.Groups[1].Value, "'([^']+)'").Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(["local", "staging"], targets);
    }

    [Fact]
    public void CleanupSql_SelectsByTheStandMarkerOnly()
    {
        var sql = File.ReadAllText(Path.Combine(RepoRoot, "scripts", "tooling", "verification-stand-cleanup.sql"));

        Assert.Contains("slug = 'vstand'", sql);
        Assert.Contains("LIKE '%@vstand.flowos.ua'", sql);
        Assert.DoesNotContain("TRUNCATE", sql, StringComparison.OrdinalIgnoreCase);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
