using FlowOS.Modules.Integrations.Domain.OAuth;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class OAuthStateTests
{
    [Fact]
    public void Generate_ProducesNonEmptyValue()
    {
        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));
        Assert.NotEmpty(state.Value);
    }

    [Fact]
    public void IsExpired_BeforeExpiry_ReturnsFalse()
    {
        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));
        Assert.False(state.IsExpired(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void IsExpired_AfterExpiry_ReturnsTrue()
    {
        var state = new OAuthState("test-state", DateTimeOffset.UtcNow.AddSeconds(-1));
        Assert.True(state.IsExpired(DateTimeOffset.UtcNow));
    }
}
