// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

// flowos-ops forwards each declared release flag into every stand compose from deploy/flowos/release-flags.txt,
// a copy of ReleaseFlags.All. A flag declared here and missing from that copy ships unforwarded and so dark
// forever (flowos-ops#2258). That list is not in this repo, so a mirror lives beside this test: the first test
// ties the mirror to the catalogue, the second ties the mirror to the real flowos-ops file when a checkout is
// present (FLOWOS_OPS_DIR, else the sibling ../flowos-ops). See docs/architecture/feature-flags.md.
public class ReleaseFlagOpsListTests
{
    private const string OpsListRelativePath = "deploy/flowos/release-flags.txt";

    [Fact]
    public void MirrorEqualsDeclaredFlagNames()
    {
        var declared = ReleaseFlags.All.Select(f => f.Name).Order(StringComparer.Ordinal).ToList();

        var mirrored = ReadNames(Path.Combine(AppContext.BaseDirectory, "ops-release-flags.txt"));

        Assert.True(
            declared.SequenceEqual(mirrored, StringComparer.Ordinal),
            "ReleaseFlags.All differs from ops-release-flags.txt. Update that mirror AND flowos-ops "
            + $"{OpsListRelativePath} in the same change. Declared: [{string.Join(", ", declared)}]; "
            + $"mirror: [{string.Join(", ", mirrored)}]");
    }

    [Fact]
    public void MirrorEqualsFlowosOpsListWhenCheckedOut()
    {
        var opsDir = Environment.GetEnvironmentVariable("FLOWOS_OPS_DIR") ?? SiblingOpsDirectory();
        var opsList = opsDir is null ? null : Path.Combine(opsDir, OpsListRelativePath);
        if (opsList is null || !File.Exists(opsList))
            return;

        var mirrored = ReadNames(Path.Combine(AppContext.BaseDirectory, "ops-release-flags.txt"));
        var ops = ReadNames(opsList);

        Assert.True(
            mirrored.SequenceEqual(ops, StringComparer.Ordinal),
            $"flowos-ops {OpsListRelativePath} differs from ops-release-flags.txt. Change both together. "
            + $"Mirror: [{string.Join(", ", mirrored)}]; flowos-ops: [{string.Join(", ", ops)}]");
    }

    private static List<string> ReadNames(string path) =>
        File.ReadAllLines(path)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Order(StringComparer.Ordinal)
            .ToList();

    private static string? SiblingOpsDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.Parent is { } parent ? Path.Combine(parent.FullName, "flowos-ops") : null;
    }
}
