using FlowOS.Tools.GitHub.Deploy;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Deploy;

public class DeployRunTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 9, 12, 0, 0, TimeSpan.Zero);

    private static DeployRunOperation WithGit(Dictionary<string, string?> responses)
        => new(new DeployBuildOperation(args => responses.TryGetValue(args, out var v) ? v : null));

    private static Dictionary<string, string?> ReleaseGit(string tag) => new()
    {
        ["rev-parse --short HEAD"] = "abc123",
        ["tag --points-at HEAD --sort=-v:refname"] = tag,
        ["describe --tags --abbrev=0"] = tag,
        ["status --porcelain"] = "",
    };

    private static Dictionary<string, string?> DevGit() => new()
    {
        ["rev-parse --short HEAD"] = "abc123",
        ["tag --points-at HEAD --sort=-v:refname"] = "",
        ["describe --tags --abbrev=0"] = "",
        ["status --porcelain"] = "",
    };

    [Theory]
    [InlineData("local", "compose.yaml", "flowos-web:local-smoke")]
    [InlineData("demo", "compose.demo.yaml", "flowos-web:demo")]
    [InlineData("staging", "compose.staging.yaml", "ghcr.io/dmykhalchenko/flowos-web:dev")]
    [InlineData("production", "compose.prod.yaml", "ghcr.io/dmykhalchenko/flowos-web:latest")]
    [InlineData("prod", "compose.prod.yaml", "ghcr.io/dmykhalchenko/flowos-web:latest")]
    public void Resolve_MapsEnvironmentToComposeAndImage(string env, string file, string tag)
    {
        var t = DeployTarget.Resolve(env);
        Assert.NotNull(t);
        Assert.Equal(file, t!.ComposeFile);
        Assert.Equal(tag, t.DefaultImageTag);
    }

    [Theory]
    [InlineData("local", false)]
    [InlineData("demo", false)]
    [InlineData("staging", true)]
    [InlineData("production", true)]
    public void Resolve_BuildsFromSource_IsInverseOfPullsFromRegistry(string env, bool pulls)
    {
        var t = DeployTarget.Resolve(env)!;
        Assert.Equal(pulls, t.PullsFromRegistry);
        Assert.Equal(!pulls, t.BuildsFromSource);
    }

    [Fact]
    public void Resolve_Demo_RunsOn8081()
        => Assert.Equal("http://127.0.0.1:8081/health/ready", DeployTarget.Resolve("demo")!.HealthUrl);

    [Fact]
    public void Run_DemoDryRun_BuildsFromSource_NoPullStep_DeployUsesBuild()
    {
        var result = WithGit(DevGit()).Run("demo", dryRun: true, skipBackup: true, "b", "r", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("demo", result.Value!.Target.Name);
        Assert.DoesNotContain(result.Value.Plan.Steps, s => s.Name == "pull");
        var deploy = result.Value.Plan.Steps.Single(s => s.Name == "deploy");
        Assert.Contains("--build", deploy.Command);
    }

    [Fact]
    public void Run_StagingDeployStep_DoesNotBuild()
    {
        var result = WithGit(DevGit()).Run("staging", dryRun: true, skipBackup: true, "b", "r", Now);

        var deploy = result.Value!.Plan.Steps.Single(s => s.Name == "deploy");
        Assert.DoesNotContain("--build", deploy.Command);
    }

    [Fact]
    public void Resolve_UnknownEnvironment_IsNull()
        => Assert.Null(DeployTarget.Resolve("qa"));

    [Fact]
    public void Run_UnknownEnvironment_Fails()
    {
        var result = WithGit(DevGit()).Run("qa", dryRun: true, skipBackup: false, "b", "r", Now);
        Assert.True(result.IsFailure);
        Assert.Contains(result.Errors, e => e.Contains("unknown_environment", StringComparison.Ordinal));
    }

    [Fact]
    public void Run_ProductionWithoutReleaseTag_Fails()
    {
        var result = WithGit(DevGit()).Run("production", dryRun: true, skipBackup: false, "b", "r", Now);
        Assert.True(result.IsFailure);
        Assert.Contains(result.Errors, e => e.Contains("production_requires_release_tag", StringComparison.Ordinal));
    }

    [Fact]
    public void Run_LocalDryRun_SucceedsWithoutReleaseTag()
    {
        var result = WithGit(DevGit()).Run("local", dryRun: true, skipBackup: false, "b", "r", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("local", result.Value!.Target.Name);
        Assert.Equal("compose.yaml", result.Value.Target.ComposeFile);
    }

    [Fact]
    public void Run_StagingDryRun_BuildsOrderedPlan()
    {
        var result = WithGit(DevGit()).Run("staging", dryRun: true, skipBackup: false, "b", "r", Now);

        Assert.True(result.IsSuccess);
        var outcome = result.Value!;
        Assert.False(outcome.Executed);
        Assert.Equal(new[] { "pull", "backup", "secrets", "deploy", "health", "record" }, outcome.Plan.Steps.Select(s => s.Name).ToArray());
        Assert.Equal("ghcr.io/dmykhalchenko/flowos-web:dev", outcome.ImageTag);
    }

    [Fact]
    public void Run_SkipBackup_OmitsBackupStep()
    {
        var result = WithGit(ReleaseGit("v1.2.0")).Run("production", dryRun: true, skipBackup: true, "b", "r", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "pull", "secrets", "deploy", "health", "record" }, result.Value!.Plan.Steps.Select(s => s.Name).ToArray());
    }

    [Fact]
    public void Run_PullStep_PullsTheResolvedImageRef()
    {
        var result = WithGit(DevGit()).Run("staging", dryRun: true, skipBackup: true, "b", "r", Now);

        var pull = result.Value!.Plan.Steps.Single(s => s.Name == "pull");
        Assert.Equal(new[] { "podman", "pull", "ghcr.io/dmykhalchenko/flowos-web:dev" }, pull.Command.ToArray());
    }

    [Fact]
    public void Run_ProductionWithDigest_PromotesWithoutReleaseTag()
    {
        const string digest = "sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        var result = WithGit(DevGit()).Run("production", dryRun: true, skipBackup: false, "b", "r", Now, digest);

        Assert.True(result.IsSuccess);
        Assert.Equal($"ghcr.io/dmykhalchenko/flowos-web@{digest}", result.Value!.ImageTag);
        Assert.Equal(digest, result.Value.Record.ImageDigest);
        // The promoted image's identity is the digest, not the local checkout's git version.
        Assert.StartsWith("promoted-", result.Value.Version.SemVer);
    }

    [Fact]
    public void Run_DigestPromotion_NeedsNoGit()
    {
        const string digest = "sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        var result = new DeployRunOperation(new DeployBuildOperation(_ => null))
            .Run("production", dryRun: true, skipBackup: false, "b", "r", Now, digest);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Run_UppercaseDigest_NormalizedToLowercase()
    {
        const string digest = "sha256:0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
        var result = WithGit(DevGit()).Run("production", dryRun: true, skipBackup: false, "b", "r", Now, digest);

        Assert.True(result.IsSuccess);
        Assert.EndsWith("@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", result.Value!.ImageTag);
    }

    [Fact]
    public void Run_InvalidImageDigest_Fails()
    {
        var result = WithGit(ReleaseGit("v1.2.0")).Run("production", dryRun: true, skipBackup: false, "b", "r", Now, "not-a-digest");

        Assert.True(result.IsFailure);
        Assert.Contains(result.Errors, e => e.Contains("invalid_image_digest", StringComparison.Ordinal));
    }

    [Fact]
    public void Run_LocalPlan_HasNoPullStep_BecauseComposeBuildsFromSource()
    {
        var result = WithGit(DevGit()).Run("local", dryRun: true, skipBackup: false, "b", "r", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "backup", "secrets", "deploy", "health", "record" }, result.Value!.Plan.Steps.Select(s => s.Name).ToArray());
    }

    [Fact]
    public void Run_ProductionWithReleaseTag_DryRunSucceeds()
    {
        var result = WithGit(ReleaseGit("v1.2.0")).Run("production", dryRun: true, skipBackup: false, "b", "r", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("1.2.0", result.Value!.Version.SemVer);
        Assert.True(result.Value.Version.IsRelease);
    }

    [Fact]
    public void BuildUpArgs_RegistryEnv_DigestPinned_PlainUp_NoForceRecreate()
    {
        var args = DeployRunOperation.BuildUpArgs(DeployTarget.Resolve("staging")!, pinnedToDigest: true);

        Assert.Equal(new[] { "compose", "-f", "compose.staging.yaml", "up", "-d" }, args);
        Assert.DoesNotContain("--force-recreate", args);
    }

    [Fact]
    public void BuildUpArgs_RegistryEnv_NotPinned_ForceRecreates_SoMovingTagApplies()
    {
        // #1145: an unpinned moving tag keeps the same image-ref string, so Compose would skip the
        // recreate — force it so the freshly pulled image is actually deployed.
        var args = DeployRunOperation.BuildUpArgs(DeployTarget.Resolve("staging")!, pinnedToDigest: false);

        Assert.Equal(new[] { "compose", "-f", "compose.staging.yaml", "up", "-d", "--force-recreate" }, args);
    }

    [Fact]
    public void BuildUpArgs_BuildFromSourceEnv_RebuildsAndNeverForceRecreates()
    {
        var args = DeployRunOperation.BuildUpArgs(DeployTarget.Resolve("local")!, pinnedToDigest: false);

        Assert.Contains("--build", args);
        Assert.DoesNotContain("--force-recreate", args);
    }

    [Fact]
    public void ReleaseRecord_FileNameIsSortableAndSerializes()
    {
        var target = DeployTarget.Resolve("production")!;
        var version = new ImageVersion("1.2.0", "abc123", IsRelease: true, ["1.2.0", "sha-abc123", "latest"]);
        var record = ReleaseRecord.From(target, version, "flowos-web:latest", "/b/prod.sql", Now);

        Assert.Equal("production-2026-06-09T12-00-00Z-abc123.json", record.FileName());
        Assert.Contains("\"semVer\": \"1.2.0\"", record.ToJson());
        Assert.Contains("\"environment\": \"production\"", record.ToJson());
    }
}
