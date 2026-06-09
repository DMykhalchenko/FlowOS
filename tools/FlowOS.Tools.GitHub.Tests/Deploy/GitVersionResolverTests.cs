using FlowOS.Tools.GitHub.Deploy;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Deploy;

public class GitVersionResolverTests
{
    [Fact]
    public void ExactCleanTag_ProducesRelease()
    {
        var v = GitVersionResolver.Resolve(new GitVersionInputs("v1.4.0", "v1.4.0", "9f3a1c", 0, Dirty: false));

        Assert.True(v.IsRelease);
        Assert.Equal("1.4.0", v.SemVer);
        Assert.Equal(new[] { "1.4.0", "sha-9f3a1c", "latest" }, v.Tags);
    }

    [Fact]
    public void ExactTagWithoutVPrefix_IsAccepted()
    {
        var v = GitVersionResolver.Resolve(new GitVersionInputs("2.0.1", null, "abc123", 0, Dirty: false));

        Assert.True(v.IsRelease);
        Assert.Equal("2.0.1", v.SemVer);
    }

    [Fact]
    public void ExactTagButDirty_FallsBackToPreRelease()
    {
        var v = GitVersionResolver.Resolve(new GitVersionInputs("v1.4.0", "v1.4.0", "9f3a1c", 0, Dirty: true));

        Assert.False(v.IsRelease);
        Assert.Equal("1.4.0-dev+9f3a1c.dirty", v.SemVer);
        Assert.Equal(new[] { "sha-9f3a1c", "dev" }, v.Tags);
        Assert.DoesNotContain("latest", v.Tags);
    }

    [Fact]
    public void AheadOfTag_EncodesDistanceAndSha()
    {
        var v = GitVersionResolver.Resolve(new GitVersionInputs(null, "v1.3.0", "deadbe", 3, Dirty: false));

        Assert.False(v.IsRelease);
        Assert.Equal("1.3.0-dev.3+deadbe", v.SemVer);
        Assert.Equal(new[] { "sha-deadbe", "dev" }, v.Tags);
    }

    [Fact]
    public void NoTags_DefaultsToZeroDev()
    {
        var v = GitVersionResolver.Resolve(new GitVersionInputs(null, null, "0a1b2c", null, Dirty: false));

        Assert.False(v.IsRelease);
        Assert.Equal("0.0.0-dev+0a1b2c", v.SemVer);
    }

    [Fact]
    public void NonSemverExactTag_IsIgnored()
    {
        var v = GitVersionResolver.Resolve(new GitVersionInputs("release-candidate", "v1.0.0", "feed01", 1, Dirty: false));

        Assert.False(v.IsRelease);
        Assert.Equal("1.0.0-dev.1+feed01", v.SemVer);
    }

    [Fact]
    public void MissingSha_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            GitVersionResolver.Resolve(new GitVersionInputs("v1.0.0", null, "  ", 0, Dirty: false)));
        Assert.Equal("deploy.short_sha_required", ex.Message);
    }
}
