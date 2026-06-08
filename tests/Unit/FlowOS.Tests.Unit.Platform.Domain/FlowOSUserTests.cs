using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class FlowOSUserTests
{
    [Fact]
    public void AssignTenant_SetsTenant_WhenUserHasNone()
    {
        var user = FlowOSUser.CreatePlatformUser("owner@example.com");
        var tenantId = TenantId.New();

        user.AssignTenant(tenantId);

        Assert.Equal(tenantId, user.TenantId);
    }

    [Fact]
    public void AssignTenant_Throws_WhenUserAlreadyHasTenant()
    {
        var user = FlowOSUser.CreateTenantUser("owner@example.com", TenantId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => user.AssignTenant(TenantId.New()));
        Assert.Equal("user.tenant_already_assigned", ex.Message);
    }
}
