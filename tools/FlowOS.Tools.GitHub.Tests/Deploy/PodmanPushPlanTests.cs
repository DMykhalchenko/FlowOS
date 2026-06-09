using FlowOS.Tools.GitHub.Deploy;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Deploy;

public class PodmanPushPlanTests
{
    [Fact]
    public void For_EmitsOnePushPerTagOnTheSamePackage()
    {
        var version = new ImageVersion("1.4.0", "9f3a1c", IsRelease: true, ["1.4.0", "sha-9f3a1c", "latest"]);

        var plan = PodmanPushPlan.For(GhcrImage.Repository, version);
        var sets = plan.ToArgumentSets();

        Assert.Equal(3, sets.Count);
        Assert.All(sets, set => Assert.Equal("push", set[0]));
        Assert.Equal(
            new[]
            {
                $"{GhcrImage.Repository}:1.4.0",
                $"{GhcrImage.Repository}:sha-9f3a1c",
                $"{GhcrImage.Repository}:latest",
            },
            sets.Select(set => set[1]).ToArray());
    }

    [Fact]
    public void ToCommandLines_OneLinePerTag()
    {
        var version = new ImageVersion("0.0.0-dev+abc123", "abc123", IsRelease: false, ["sha-abc123", "dev"]);

        var lines = PodmanPushPlan.For(GhcrImage.Repository, version).ToCommandLines()
            .Split('\n', '\r').Where(l => l.Length > 0).ToArray();

        Assert.Equal(
            new[]
            {
                $"podman push {GhcrImage.Repository}:sha-abc123",
                $"podman push {GhcrImage.Repository}:dev",
            },
            lines);
    }
}
