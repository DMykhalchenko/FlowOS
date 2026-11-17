// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

// Declaring a release flag needs edits in several places and each older guard sees only one of them
// (ReleaseFlagOpsListTests the mirror and the ops list, ReleaseFlagPassthroughGuardTests the composes).
// This test names EVERY missing place of every declared flag in one message (flowos-ops#2781):
// appsettings.Staging.json, the docs/process/feature-flags.md table, and — where flowos-ops is checked out
// (FLOWOS_OPS_DIR, else the sibling ../flowos-ops) — the three stand composes.
public class ReleaseFlagDeclarationPlacesTests
{
    // Flags declared before this guard whose row is not yet in the doc table. Shrink it, never grow it:
    // a new flag gets its row in the same change.
    private static readonly HashSet<string> DocTableBaseline =
    [
        "Release.Attendance.WalkInUnmarkedItem",
        "Release.Booking.RouteByOwner",
        "Release.Integrations.AirAlarmSource",
        "Release.Integrations.GoogleBusinessProfile",
        "Release.Integrations.GoogleMeetLink",
        "Release.Integrations.PowerSchedule",
        "Release.Integrations.Zoom",
        "Release.Scheduling.MinBookingsCancel",
    ];

    [Fact]
    public void EveryDeclaredFlagHasItsPlaces()
    {
        var root = RepoRoot();
        var stagingKeys = StagingKeys(Path.Combine(root, "src/Web/FlowOS.Web/appsettings.Staging.json"));
        var doc = File.ReadAllText(Path.Combine(root, "docs/process/feature-flags.md"));
        var opsDir = Environment.GetEnvironmentVariable("FLOWOS_OPS_DIR") ?? Path.Combine(Directory.GetParent(root)!.FullName, "flowos-ops");
        var composes = new[] { "staging", "prod", "demo" }
            .Select(stand => (Stand: stand, Path: Path.Combine(opsDir, $"deploy/flowos/{stand}/compose.yaml")))
            .Where(c => File.Exists(c.Path))
            .Select(c => (c.Stand, Text: File.ReadAllText(c.Path)))
            .ToList();

        var missing = new List<string>();
        foreach (var flag in ReleaseFlags.All.OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            if (!stagingKeys.Contains(flag.ConfigKey))
                missing.Add($"{flag.Name}: src/Web/FlowOS.Web/appsettings.Staging.json has no value for '{flag.ConfigKey}'");

            if (!DocTableBaseline.Contains(flag.Name) && !doc.Contains($"`{flag.Name}`", StringComparison.Ordinal))
                missing.Add($"{flag.Name}: docs/process/feature-flags.md has no row for it");

            var envName = "Release__" + flag.Name["Release.".Length..].Replace(".", "__");
            foreach (var (stand, text) in composes)
                if (!text.Contains(envName + ":", StringComparison.Ordinal))
                    missing.Add($"{flag.Name}: flowos-ops deploy/flowos/{stand}/compose.yaml does not pass {envName}");
        }

        Assert.True(
            missing.Count == 0,
            "A declared release flag is missing from places that must change with it (ReleaseFlags.cs, "
            + "ops-release-flags.txt and flowos-ops release-flags.txt are checked by ReleaseFlagOpsListTests):\n"
            + string.Join("\n", missing));
    }

    [Fact]
    public void DocTableBaselineHoldsOnlyFlagsStillMissingFromTheDoc()
    {
        var doc = File.ReadAllText(Path.Combine(RepoRoot(), "docs/process/feature-flags.md"));
        var declared = ReleaseFlags.All.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);

        var stale = DocTableBaseline
            .Where(n => !declared.Contains(n) || doc.Contains($"`{n}`", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            stale.Count == 0,
            "DocTableBaseline names flags that are no longer declared or now have a doc row; remove them: "
            + string.Join(", ", stale));
    }

    private static HashSet<string> StagingKeys(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (json.RootElement.TryGetProperty("Release", out var release))
            Walk(release, "Release", keys);
        return keys;
    }

    private static void Walk(JsonElement node, string prefix, HashSet<string> keys)
    {
        foreach (var p in node.EnumerateObject().Where(p => !p.Name.StartsWith("//", StringComparison.Ordinal)))
        {
            var key = $"{prefix}:{p.Name}";
            if (p.Value.ValueKind == JsonValueKind.Object)
                Walk(p.Value, key, keys);
            else
                keys.Add(key);
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test binaries");
    }
}
