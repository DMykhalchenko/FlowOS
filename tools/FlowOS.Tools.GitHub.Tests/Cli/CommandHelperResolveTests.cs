using FlowOS.Tools.GitHub.Cli;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Cli;

/// <summary>
/// Regression for #755: commands must resolve --owner/--repo/--project from the config default
/// when the arg is absent, not require the arg explicitly.
/// </summary>
public class CommandHelperResolveTests
{
    [Fact]
    public void Resolve_ArgPresent_WinsOverConfig()
        => Assert.Equal("from-arg", CommandHelper.Resolve(["--owner", "from-arg"], "--owner", "from-config"));

    [Fact]
    public void Resolve_ArgAbsent_FallsBackToConfigDefault()
        => Assert.Equal("from-config", CommandHelper.Resolve(["--repo", "x"], "--owner", "from-config"));

    [Fact]
    public void Resolve_ArgAndConfigAbsent_UsesHardDefaultOrNull()
    {
        Assert.Null(CommandHelper.Resolve([], "--owner", null));
        Assert.Equal("fallback", CommandHelper.Resolve([], "--owner", null, "fallback"));
    }

    [Fact]
    public void Resolve_EmptyConfigDefault_IsTreatedAsMissingByCallers()
    {
        // Config not configured → empty string; commands guard with IsNullOrWhiteSpace.
        var resolved = CommandHelper.Resolve([], "--owner", string.Empty);
        Assert.True(string.IsNullOrWhiteSpace(resolved));
    }
}
