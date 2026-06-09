using FlowOS.Tools.GitHub.Deploy;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Deploy;

public class PodmanBuildPlanTests
{
    private static readonly DateTimeOffset Created = new(2026, 6, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ToArguments_EmitsTagPerImageTagAndOciLabels()
    {
        var version = new ImageVersion("1.4.0", "9f3a1c", IsRelease: true, ["1.4.0", "sha-9f3a1c", "latest"]);
        var plan = PodmanBuildPlan.Create("flowos-web", version, Created, "Containerfile", ".");

        var args = plan.ToArguments();

        Assert.Equal("build", args[0]);
        Assert.Contains("-f", args);
        Assert.Contains("flowos-web:1.4.0", args);
        Assert.Contains("flowos-web:sha-9f3a1c", args);
        Assert.Contains("flowos-web:latest", args);
        Assert.Contains("VERSION=1.4.0", args);
        Assert.Contains("org.opencontainers.image.version=1.4.0", args);
        Assert.Contains("org.opencontainers.image.revision=9f3a1c", args);
        Assert.Contains("org.opencontainers.image.created=2026-06-09T12:00:00Z", args);
        Assert.Equal(".", args[^1]);
    }

    [Fact]
    public void ToArguments_HasOneTagFlagPerTag()
    {
        var version = new ImageVersion("0.0.0-dev+abc123", "abc123", IsRelease: false, ["sha-abc123", "dev"]);
        var plan = PodmanBuildPlan.Create("flowos-web", version, Created, "Containerfile", ".");

        var tagFlags = plan.ToArguments().Count(a => a == "-t");

        Assert.Equal(2, tagFlags);
    }

    [Fact]
    public void ToCommandLine_StartsWithPodmanBuild()
    {
        var version = new ImageVersion("1.0.0", "abc123", IsRelease: true, ["1.0.0", "sha-abc123", "latest"]);
        var plan = PodmanBuildPlan.Create("flowos-web", version, Created, "Containerfile", ".");

        Assert.StartsWith("podman build ", plan.ToCommandLine());
    }
}
