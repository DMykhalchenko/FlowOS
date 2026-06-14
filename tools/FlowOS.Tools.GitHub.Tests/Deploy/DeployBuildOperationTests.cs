using FlowOS.Tools.GitHub.Deploy;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Deploy;

public class DeployBuildOperationTests
{
    private static DeployBuildOperation WithGit(Dictionary<string, string?> responses)
        => new(args => responses.TryGetValue(args, out var v) ? v : null);

    [Fact]
    public void ProbeGit_ParsesTagShaAheadAndDirty()
    {
        var op = WithGit(new()
        {
            ["rev-parse --short HEAD"] = "9f3a1c\n",
            ["tag --points-at HEAD --sort=-v:refname"] = "",
            ["describe --tags --abbrev=0"] = "v1.3.0\n",
            ["rev-list --count v1.3.0..HEAD"] = "3\n",
            ["status --porcelain"] = " M src/Foo.cs\n",
        });

        var inputs = op.ProbeGit();

        Assert.Null(inputs.ExactTag);
        Assert.Equal("v1.3.0", inputs.LatestTag);
        Assert.Equal("9f3a1c", inputs.ShortSha);
        Assert.Equal(3, inputs.CommitsSinceTag);
        Assert.True(inputs.Dirty);
    }

    [Fact]
    public void ResolveVersion_OnExactTag_IsRelease()
    {
        var op = WithGit(new()
        {
            ["rev-parse --short HEAD"] = "abc123",
            ["tag --points-at HEAD --sort=-v:refname"] = "v2.1.0\n",
            ["describe --tags --abbrev=0"] = "v2.1.0",
            ["rev-list --count v2.1.0..HEAD"] = "0",
            ["status --porcelain"] = "",
        });

        var v = op.ResolveVersion();

        Assert.True(v.IsRelease);
        Assert.Equal("2.1.0", v.SemVer);
    }

    [Fact]
    public void ProbeGit_PrefersCleanSemverTag_WhenSlugTagSharesCommit()
    {
        // git's -v:refname sort lists the descriptive slug ahead of the clean tag; the resolver must
        // still recognise the release (#1148).
        var op = WithGit(new()
        {
            ["rev-parse --short HEAD"] = "20d13a0",
            ["tag --points-at HEAD --sort=-v:refname"] = "v0.5.0-practitioner-platform\nv0.5.0\n",
            ["describe --tags --abbrev=0"] = "v0.5.0",
            ["rev-list --count v0.5.0..HEAD"] = "0",
            ["status --porcelain"] = "",
        });

        Assert.Equal("v0.5.0", op.ProbeGit().ExactTag);

        var v = op.ResolveVersion();
        Assert.True(v.IsRelease);
        Assert.Equal("0.5.0", v.SemVer);
    }

    [Fact]
    public void ProbeGit_FallsBackToFirstTag_WhenNoCleanSemverAtHead()
    {
        var op = WithGit(new()
        {
            ["rev-parse --short HEAD"] = "abc123",
            ["tag --points-at HEAD --sort=-v:refname"] = "nightly-2026-06-14\nrc-2\n",
            ["describe --tags --abbrev=0"] = "v0.5.0",
            ["rev-list --count v0.5.0..HEAD"] = "4",
            ["status --porcelain"] = "",
        });

        Assert.Equal("nightly-2026-06-14", op.ProbeGit().ExactTag);
        Assert.False(op.ResolveVersion().IsRelease);
    }

    [Fact]
    public void Build_DryRun_ReturnsPlanWithoutRunningPodman()
    {
        var op = WithGit(new()
        {
            ["rev-parse --short HEAD"] = "abc123",
            ["tag --points-at HEAD --sort=-v:refname"] = "",
            ["describe --tags --abbrev=0"] = "",
            ["status --porcelain"] = "",
        });

        var result = op.Build(GhcrImage.Repository, "Containerfile", ".", dryRun: true, push: true, new(2026, 6, 9, 0, 0, 0, TimeSpan.Zero));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.DryRun);
        Assert.False(result.Value.Pushed);
        Assert.Equal(0, result.Value.ExitCode);
        Assert.Contains($"{GhcrImage.Repository}:sha-abc123", result.Value.Plan.ToArguments());
    }

    [Fact]
    public void Build_DryRun_PushPlanCoversEveryTagOnTheGhcrPackage()
    {
        var op = WithGit(new()
        {
            ["rev-parse --short HEAD"] = "abc123",
            ["tag --points-at HEAD --sort=-v:refname"] = "v1.2.0",
            ["describe --tags --abbrev=0"] = "v1.2.0",
            ["rev-list --count v1.2.0..HEAD"] = "0",
            ["status --porcelain"] = "",
        });

        var push = op.Build(GhcrImage.Repository, "Containerfile", ".", dryRun: true, push: true, DateTimeOffset.UnixEpoch).Value!.Push;

        Assert.All(push.ToArgumentSets(), set => Assert.Equal("push", set[0]));
        Assert.Equal(
            new[]
            {
                $"{GhcrImage.Repository}:1.2.0",
                $"{GhcrImage.Repository}:sha-abc123",
                $"{GhcrImage.Repository}:latest",
            },
            push.ToArgumentSets().Select(set => set[1]).ToArray());
    }

    [Fact]
    public void Build_WhenGitUnavailable_Fails()
    {
        var op = WithGit(new() { ["rev-parse --short HEAD"] = null });

        var result = op.Build(GhcrImage.Repository, "Containerfile", ".", dryRun: true, push: true, DateTimeOffset.UnixEpoch);

        Assert.True(result.IsFailure);
        Assert.Contains("deploy.git_unavailable", result.Errors);
    }
}
