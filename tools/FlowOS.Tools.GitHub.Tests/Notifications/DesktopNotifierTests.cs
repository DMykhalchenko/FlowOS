using FlowOS.Tools.GitHub.Notifications;

namespace FlowOS.Tools.GitHub.Tests.Notifications;

public sealed class DesktopNotifierTests
{
    [Theory]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("TRUE")]
    [InlineData("yes")]
    public void IsSuppressed_True_WhenOptOutTruthy(string value)
        => Assert.True(DesktopNotifier.IsSuppressed(_ => value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("false")]
    public void IsSuppressed_False_WhenUnsetOrFalsey(string? value)
        => Assert.False(DesktopNotifier.IsSuppressed(_ => value));

    [Fact]
    public void IsSuppressed_ReadsTheOptOutVariable()
    {
        string? seen = null;
        DesktopNotifier.IsSuppressed(name => { seen = name; return null; });
        Assert.Equal(DesktopNotifier.OptOutEnvVar, seen);
    }
}
