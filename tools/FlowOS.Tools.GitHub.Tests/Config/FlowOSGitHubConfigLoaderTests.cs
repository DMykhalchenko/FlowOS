using FlowOS.Tools.GitHub.Cli;
using FlowOS.Tools.GitHub.Config;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Config;

public sealed class FlowOSGitHubConfigLoaderTests
{
    private const string ValidConfig = """
        {
          "repository": { "owner": "TestOwner", "name": "TestRepo" },
          "project": { "title": "Test Project" },
          "paths": {
            "backlogMap": "custom/path/backlog-map.json",
            "stateOutput": ".tmp/custom/state.json",
            "driftOutput": ".tmp/custom/drift.md",
            "driftJsonOutput": ".tmp/custom/drift.json",
            "driftPlanOutput": ".tmp/custom/plan.md"
          }
        }
        """;

    // A fresh, non-existent base directory + a no-op env reader make Load hermetic: no ambient
    // config discovery (CWD-relative) and no FLOWOS_* env overrides leak into the assertions.
    private static string HermeticDir() => Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private static readonly Func<string, string?> NoEnv = _ => null;

    [Fact]
    public void Load_ReturnsEmptyConfig_WhenNoConfigFileExists()
    {
        var config = FlowOSGitHubConfigLoader.Load(Array.Empty<string>(), HermeticDir(), NoEnv);

        Assert.NotNull(config);
        Assert.Equal(string.Empty, config.Repository.Owner);
        Assert.Equal(string.Empty, config.Repository.Name);
    }

    [Fact]
    public void Load_ReadsConfigFromExplicitPath_WhenConfigArgProvided()
    {
        var tempFile = WriteTempConfig(ValidConfig);
        try
        {
            var config = FlowOSGitHubConfigLoader.Load(new[] { "--config", tempFile }, HermeticDir(), NoEnv);

            Assert.Equal("TestOwner", config.Repository.Owner);
            Assert.Equal("TestRepo", config.Repository.Name);
            Assert.Equal("Test Project", config.Project.Title);
            Assert.Equal("custom/path/backlog-map.json", config.Paths.BacklogMap);
            Assert.Equal(".tmp/custom/state.json", config.Paths.StateOutput);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void Load_ReturnsEmptyConfig_WhenConfigFileNotFound()
    {
        var config = FlowOSGitHubConfigLoader.Load(new[] { "--config", "/nonexistent/config.json" }, HermeticDir(), NoEnv);

        Assert.NotNull(config);
        Assert.Equal(string.Empty, config.Repository.Owner);
    }

    [Fact]
    public void CommandHelper_Resolve_PrefersExplicitArg_OverConfigValue()
    {
        var args = new[] { "--owner", "ExplicitOwner", "--repo", "ExplicitRepo" };

        var resolved = CommandHelper.Resolve(args, "--owner", "ConfigOwner");

        Assert.Equal("ExplicitOwner", resolved);
    }

    [Fact]
    public void CommandHelper_Resolve_UsesConfigValue_WhenArgMissing()
    {
        var args = Array.Empty<string>();

        var resolved = CommandHelper.Resolve(args, "--owner", "ConfigOwner");

        Assert.Equal("ConfigOwner", resolved);
    }

    [Fact]
    public void CommandHelper_Resolve_UsesHardDefault_WhenArgAndConfigBothMissing()
    {
        var args = Array.Empty<string>();

        var resolved = CommandHelper.Resolve(args, "--backlog-map", null, "scripts/github/backlog-map.flowos.json");

        Assert.Equal("scripts/github/backlog-map.flowos.json", resolved);
    }

    [Fact]
    public void CommandHelper_Resolve_ReturnsNull_WhenAllSourcesMissing()
    {
        var args = Array.Empty<string>();

        var resolved = CommandHelper.Resolve(args, "--owner", null);

        Assert.Null(resolved);
    }

    [Fact]
    public void CommandHelper_Resolve_IgnoresEmptyConfigValue()
    {
        var args = Array.Empty<string>();

        var resolved = CommandHelper.Resolve(args, "--owner", "   ", "FallbackOwner");

        Assert.Equal("FallbackOwner", resolved);
    }

    [Fact]
    public void Load_PathDefaults_AreCorrect_WhenNoConfigProvided()
    {
        var config = FlowOSGitHubConfigLoader.Load(Array.Empty<string>(), HermeticDir(), NoEnv);

        Assert.Equal(".tmp/flowos/state/github-state.json", config.Paths.StateOutput);
        Assert.Equal(".tmp/flowos/drift/backlog-drift.md", config.Paths.DriftOutput);
        Assert.Equal(".tmp/flowos/drift/backlog-drift.json", config.Paths.DriftJsonOutput);
        Assert.Equal(".tmp/flowos/drift/backlog-drift-apply-plan.md", config.Paths.DriftPlanOutput);
        Assert.Equal("scripts/github/backlog-map.flowos.json", config.Paths.BacklogMap);
    }

    private static string WriteTempConfig(string content)
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, content);
        return path;
    }
}
