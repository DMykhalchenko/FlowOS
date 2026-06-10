using FlowOS.Tools.GitHub.Deploy;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Deploy;

public class DeployComposeTests
{
    private static readonly DeployComposeOperation Op = new();

    [Fact]
    public void Down_Demo_DryRun_PlansComposeDown()
    {
        var result = Op.Down("demo", dryRun: true);

        Assert.True(result.IsSuccess);
        var outcome = result.Value!;
        Assert.False(outcome.Executed);
        Assert.Equal("demo", outcome.Target.Name);
        var step = Assert.Single(outcome.Plan.Steps);
        Assert.Equal("down", step.Name);
        Assert.Equal(new[] { "podman", "compose", "-f", "compose.demo.yaml", "down" }, step.Command.ToArray());
    }

    [Fact]
    public void Down_UnknownEnvironment_Fails()
    {
        var result = Op.Down("qa", dryRun: true);

        Assert.True(result.IsFailure);
        Assert.Contains(result.Errors, e => e.Contains("unknown_environment", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("local", "compose.yaml")]
    [InlineData("demo", "compose.demo.yaml")]
    public void Reset_BuildFromSourceEnv_DryRun_DropsVolumeThenRebuilds(string env, string file)
    {
        var result = Op.Reset(env, dryRun: true);

        Assert.True(result.IsSuccess);
        var steps = result.Value!.Plan.Steps;
        Assert.Equal(new[] { "down", "up" }, steps.Select(s => s.Name).ToArray());
        Assert.Equal(new[] { "podman", "compose", "-f", file, "down", "-v" }, steps[0].Command.ToArray());
        Assert.Equal(new[] { "podman", "compose", "-f", file, "up", "-d", "--build" }, steps[1].Command.ToArray());
    }

    [Theory]
    [InlineData("staging")]
    [InlineData("production")]
    [InlineData("prod")]
    public void Reset_RegistryBackedEnv_IsRefused(string env)
    {
        var result = Op.Reset(env, dryRun: true);

        Assert.True(result.IsFailure);
        Assert.Contains(result.Errors, e => e.Contains("reset_refused_for_registry_env", StringComparison.Ordinal));
    }

    [Fact]
    public void Reset_UnknownEnvironment_Fails()
    {
        var result = Op.Reset("qa", dryRun: true);

        Assert.True(result.IsFailure);
        Assert.Contains(result.Errors, e => e.Contains("unknown_environment", StringComparison.Ordinal));
    }
}
