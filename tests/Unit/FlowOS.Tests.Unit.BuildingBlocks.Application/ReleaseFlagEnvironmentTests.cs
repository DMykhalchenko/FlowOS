// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

// Owner rule (2026-10-18): everything behind a release flag is ON at staging, because it cannot be tested otherwise, and OFF in
// production until the owner says so (docs/process/feature-flags.md). These read the real appsettings files of the Web host, so a
// flag declared in ReleaseFlags.All and forgotten in Staging.json turns the build red instead of staying dark and unnoticed.
// An environment variable beats these files, so the stand compose must not default a flag to false on staging (flowos-ops#2461).
public sealed class ReleaseFlagEnvironmentTests
{
    // A flag that must NOT be on at staging yet, with the reason. Each entry is a decision, not a convenience: remove it in the same
    // change that turns the flag on.
    private static readonly IReadOnlyDictionary<string, string> NotYetOnAtStaging = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Release.Memberships.TeacherGift"] = "#12603 (author's call, not an owner ruling): off at staging until the last layer of the stack, since a plan marked as a gift cannot be bought before it; that PR turns it on and removes this entry",
        ["Release.Account.TelegramSignIn"] = "owner 2026-10-30 (#9154): Telegram is not an entry point; the bot is not needed",
        ["Release.Integrations.GoogleMeetLink"] = "owner 2026-11-14 (#10259, DEC-406): off at staging until the walk of the Meet link with a real account is recorded in google-integrations-setup.md; switched on for the walk and then on for good",
        ["Release.Scheduling.OwnDisciplineCheck"] = "#7669 layer 2 (author's call, not an owner ruling): off at staging until layer 4 gives a teacher the pills of their list and «+ інша»; before it a class of a teacher whose profile lacks the discipline would be refused; the layer-4 PR turns it on and removes this entry",
    };

    // Production runs a flag only on the owner's word; the allowlist is that word, written down. Add a name here in the PR that turns it on.
    private static readonly IReadOnlySet<string> OnInProduction = new HashSet<string>(StringComparer.Ordinal)
    {
        "Release.Delivery.ReleaseNotifications",
    };

    [Fact]
    public void EveryDeclaredFlagIsOnAtStaging_ExceptTheNamedOnes()
    {
        var staging = EffectiveFlags("appsettings.Staging.json");

        var missing = ReleaseFlags.All
            .Select(f => f.Name)
            .Where(name => !NotYetOnAtStaging.ContainsKey(name))
            .Where(name => !staging.TryGetValue(name, out var on) || !on)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            missing.Count == 0,
            "A declared release flag is not `true` in staging's effective settings (appsettings.json overlaid by appsettings.Staging.json; owner rule: on at staging): "
            + string.Join(", ", missing)
            + ". Set it in src/Web/FlowOS.Web/appsettings.Staging.json in the PR that declares it; if it must stay off, name it in NotYetOnAtStaging with the reason.");
    }

    [Fact]
    public void AFlagOnTheStagingExceptionListIsStillDeclared_AndStillOff()
    {
        var declared = ReleaseFlags.All.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        var staging = EffectiveFlags("appsettings.Staging.json");

        var stale = NotYetOnAtStaging.Keys.Where(name => !declared.Contains(name)).ToList();
        var contradicted = NotYetOnAtStaging.Keys.Where(name => staging.TryGetValue(name, out var on) && on).ToList();

        Assert.True(stale.Count == 0, "NotYetOnAtStaging names a flag that is no longer declared: " + string.Join(", ", stale));
        Assert.True(
            contradicted.Count == 0,
            "A flag is on the staging exception list AND `true` in Staging.json; drop it from the list: " + string.Join(", ", contradicted));
    }

    [Fact]
    public void ProductionRunsNoFlagTheOwnerHasNotAllowed()
    {
        var unexpected = FlagsOnWithoutTheOwnersWord(EffectiveFlags("appsettings.Production.json"));

        Assert.True(
            unexpected.Count == 0,
            "A release flag is `true` in production's effective settings (appsettings.json overlaid by appsettings.Production.json) without being on the allowlist: "
            + string.Join(", ", unexpected)
            + ". Production turns a flag on only at the owner's word — add it to OnInProduction in that PR, and look in appsettings.json too: a flag on in the base file reaches production.");
    }

    [Fact]
    public void TheReaderSeesAFlagThatIsOn_AndOneThatIsAbsent()
    {
        using var document = JsonDocument.Parse("""{ "Release": { "A": { "//B": "note", "B": true, "C": false }, "D": { "E": true } } }""");

        var flags = Flatten(document.RootElement);

        Assert.True(flags["Release.A.B"]);
        Assert.False(flags["Release.A.C"]);
        Assert.True(flags["Release.D.E"]);
        Assert.False(flags.ContainsKey("Release.A.//B"));
        Assert.False(flags.ContainsKey("Release.Z.Z"));
    }

    private static List<string> FlagsOnWithoutTheOwnersWord(Dictionary<string, bool> productionEffective) =>
        productionEffective
            .Where(kv => kv.Value && !OnInProduction.Contains(kv.Key))
            .Select(kv => kv.Key)
            .Order(StringComparer.Ordinal)
            .ToList();

    [Fact]
    public void AFlagOnInTheBaseFile_ReachesProduction_AndTurnsTheGuardRed()
    {
        var baseFile = new Dictionary<string, bool> { ["Release.Scheduling.EventWizard"] = true };
        var productionFile = new Dictionary<string, bool> { ["Release.Delivery.ReleaseNotifications"] = true };

        var unexpected = FlagsOnWithoutTheOwnersWord(Overlay(baseFile, productionFile));

        Assert.Equal(["Release.Scheduling.EventWizard"], unexpected);
    }

    [Fact]
    public void AllowedFlagsAndOffFlagsDoNotTurnTheProductionGuardRed()
    {
        var effective = new Dictionary<string, bool>
        {
            ["Release.Delivery.ReleaseNotifications"] = true,
            ["Release.Scheduling.EventWizard"] = false,
        };

        Assert.Empty(FlagsOnWithoutTheOwnersWord(effective));
    }

    [Fact]
    public void AnEnvironmentFileOverridesTheBase_AndInheritsWhatItDoesNotSay()
    {
        var baseFlags = new Dictionary<string, bool> { ["Release.A.B"] = true, ["Release.A.C"] = true };
        var overlay = new Dictionary<string, bool> { ["Release.A.C"] = false, ["Release.D.E"] = true };

        var effective = Overlay(baseFlags, overlay);

        Assert.True(effective["Release.A.B"]);
        Assert.False(effective["Release.A.C"]);
        Assert.True(effective["Release.D.E"]);
    }

    // What the host actually runs: appsettings.json, then the environment's file on top. A flag switched on in the base file would
    // reach production too, so the guards judge the merge and not the environment file alone.
    private static Dictionary<string, bool> EffectiveFlags(string environmentFile) =>
        Overlay(ReadFlags("appsettings.json"), ReadFlags(environmentFile));

    private static Dictionary<string, bool> Overlay(Dictionary<string, bool> baseFlags, Dictionary<string, bool> overlay)
    {
        var effective = new Dictionary<string, bool>(baseFlags, StringComparer.Ordinal);
        foreach (var (name, on) in overlay)
            effective[name] = on;
        return effective;
    }

    // The Web host's own file, found from the solution root: the guard reads what the host reads, not a copy.
    private static Dictionary<string, bool> ReadFlags(string fileName)
    {
        var path = Path.Combine(SolutionRoot(), "src", "Web", "FlowOS.Web", fileName);
        Assert.True(File.Exists(path), $"{path} does not exist; the guard reads the Web host's real settings.");

        using var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        return Flatten(document.RootElement);
    }

    // Release:Group:Name -> "Release.Group.Name", booleans only; the "//Name" keys are the files' own documentation.
    private static Dictionary<string, bool> Flatten(JsonElement root)
    {
        var flags = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (root.TryGetProperty("Release", out var release) && release.ValueKind == JsonValueKind.Object)
            Walk(release, "Release", flags);
        return flags;
    }

    private static void Walk(JsonElement node, string path, Dictionary<string, bool> flags)
    {
        foreach (var property in node.EnumerateObject())
        {
            if (property.Name.StartsWith("//", StringComparison.Ordinal))
                continue;

            var name = $"{path}.{property.Name}";
            switch (property.Value.ValueKind)
            {
                case JsonValueKind.Object:
                    Walk(property.Value, name, flags);
                    break;
                case JsonValueKind.True:
                case JsonValueKind.False:
                    flags[name] = property.Value.GetBoolean();
                    break;
            }
        }
    }

    private static string SolutionRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln was not found above the test output directory.");
    }
}
