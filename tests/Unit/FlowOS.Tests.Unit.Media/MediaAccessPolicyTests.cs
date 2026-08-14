using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class MediaAccessPolicyTests
{
    [Fact]
    public void TenantMedia_ReadableWithinOwningTenant()
    {
        var tenant = TenantId.New();
        Assert.True(MediaAccessPolicy.IsReadable(MediaScope.ForTenant(tenant), tenant));
    }

    [Fact]
    public void TenantMedia_NotReadableFromAnotherTenant()
    {
        Assert.False(MediaAccessPolicy.IsReadable(MediaScope.ForTenant(TenantId.New()), TenantId.New()));
    }

    [Fact]
    public void TenantMedia_NotReadableFromNonTenantContext()
    {
        // tenant↔platform mismatch: a global/platform request reaching tenant-owned media.
        Assert.False(MediaAccessPolicy.IsReadable(MediaScope.ForTenant(TenantId.New()), currentTenant: null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PlatformMedia_ReadableByAnyAuthenticatedCaller(bool withinSomeTenant)
    {
        var scope = MediaScope.ForPlatform(new PlatformActorId(Guid.NewGuid()));
        TenantId? current = withinSomeTenant ? TenantId.New() : null;

        Assert.True(MediaAccessPolicy.IsReadable(scope, current));
    }

    [Fact]
    public void PublicTenantMedia_ReadableByAnonymousVisitor()
    {
        var scope = MediaScope.ForPublicTenant(TenantId.New());

        Assert.True(MediaAccessPolicy.IsReadable(scope, currentTenant: null));
    }

    [Fact]
    public void PublicTenantMedia_ReadableFromAnotherTenantsContext()
    {
        var scope = MediaScope.ForPublicTenant(TenantId.New());

        Assert.True(MediaAccessPolicy.IsReadable(scope, TenantId.New()));
    }
}
