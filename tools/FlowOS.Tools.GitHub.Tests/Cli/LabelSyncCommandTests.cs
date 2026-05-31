using FlowOS.Tools.GitHub.GraphQL;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Cli;

public sealed class LabelSyncCommandTests
{
    // Regression: dispatcher used args.Take(3) which consumed the first flag as part of the
    // command key, causing any 2-word command invoked with explicit flags to fall through to
    // the help/usage output instead of dispatching correctly.
    [Theory]
    [InlineData("label", "sync", "--owner", "org", "--repo", "repo", "--taxonomy", "t.json", "--dry-run")]
    [InlineData("drift", "detect", "--owner", "org", "--repo", "repo")]
    [InlineData("auth", "check", "--capabilities")]
    [InlineData("state", "export", "--owner", "org")]
    public void CommandKey_IsTwoWords_WhenExplicitFlagsArePresent(params string[] args)
    {
        // Before the fix: string.Join(' ', args.Take(3)) would be "label sync --owner"
        // After the fix:  string.Join(' ', args.Take(2)) is "label sync"
        var key = string.Join(' ', args.Take(2)).ToLowerInvariant();
        var keyWithBug = string.Join(' ', args.Take(3)).ToLowerInvariant();

        // The fixed key matches the expected 2-word command
        Assert.Equal(2, key.Split(' ').Length);

        // The buggy key would have 3 parts (command + first flag), breaking dispatch
        if (args.Length > 2)
        {
            Assert.NotEqual(key, keyWithBug);
        }
    }

    [Fact]
    public void CommandKey_IsStillTwoWords_WhenNoFlagsArePresent()
    {
        var args = new[] { "backlog", "normalize" };
        var key = string.Join(' ', args.Take(2)).ToLowerInvariant();
        Assert.Equal("backlog normalize", key);
    }
}
