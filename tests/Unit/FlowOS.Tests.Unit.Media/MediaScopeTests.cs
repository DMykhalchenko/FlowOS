using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class MediaScopeTests
{
    [Fact]
    public void TenantScope_RoundTripsThroughTheKey()
    {
        var scope = MediaScope.ForTenant(TenantId.New());

        Assert.True(MediaScope.TryFromKey(scope.ToKey(Guid.NewGuid()), out var parsed));
        Assert.Equal(scope, parsed);
        Assert.Equal(MediaOwnerKind.Tenant, parsed.Kind);
    }

    [Fact]
    public void PlatformScope_RoundTripsThroughTheKey()
    {
        var scope = MediaScope.ForPlatform(new PlatformActorId(Guid.NewGuid()));

        Assert.True(MediaScope.TryFromKey(scope.ToKey(Guid.NewGuid()), out var parsed));
        Assert.Equal(scope, parsed);
        Assert.Equal(MediaOwnerKind.Platform, parsed.Kind);
    }

    [Fact]
    public void PublicTenantScope_RoundTripsThroughTheKey()
    {
        var scope = MediaScope.ForPublicTenant(TenantId.New());

        Assert.True(MediaScope.TryFromKey(scope.ToKey(Guid.NewGuid()), out var parsed));
        Assert.Equal(scope, parsed);
        Assert.Equal(MediaOwnerKind.PublicTenant, parsed.Kind);
    }

    [Fact]
    public void ToKey_IsNonEnumerable_DifferentRandomYieldsDifferentKey()
    {
        var scope = MediaScope.ForTenant(TenantId.New());
        Assert.NotEqual(scope.ToKey(Guid.NewGuid()), scope.ToKey(Guid.NewGuid()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("notscoped")]
    [InlineData("x.deadbeef.deadbeef")]
    [InlineData("t.not-a-guid.also-not")]
    [InlineData("t.00000000000000000000000000000000")]
    public void TryFromKey_RejectsMalformedKey(string key)
    {
        Assert.False(MediaScope.TryFromKey(key, out _));
    }
}
