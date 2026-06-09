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
    [InlineData("staging", "compose.staging.yaml", "flowos-web:dev")]
    [InlineData("production", "compose.prod.yaml", "flowos-web:latest")]
    [InlineData("prod", "compose.prod.yaml", "flowos-web:latest")]
    public void Resolve_MapsEnvironmentToComposeAndImage(string env, string file, string tag)
    {
        var t = DeployTarget.Resolve(env);
        Assert.NotNull(t);
        Assert.Equal(file, t!.ComposeFile);
        Assert.Equal(tag, t.DefaultImageTag);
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
        Assert.Equal(new[] { "backup", "deploy", "health", "record" }, outcome.Plan.Steps.Select(s => s.Name).ToArray());
        Assert.Equal("flowos-web:dev", outcome.ImageTag);
    }

    [Fact]
    public void Run_SkipBackup_OmitsBackupStep()
    {
        var result = WithGit(ReleaseGit("v1.2.0")).Run("production", dryRun: true, skipBackup: true, "b", "r", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "deploy", "health", "record" }, result.Value!.Plan.Steps.Select(s => s.Name).ToArray());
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
