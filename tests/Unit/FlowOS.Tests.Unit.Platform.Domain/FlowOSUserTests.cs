using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class FlowOSUserTests
{
    [Fact]
    public void CreatePlatformUser_WithNoAttribution_LeavesAttributionNull()
    {
        var user = FlowOSUser.CreatePlatformUser("owner@example.com");

        Assert.Null(user.Attribution);
    }

    [Fact]
    public void CreatePlatformUser_WithAttribution_AttachesItToTheUser()
    {
        var attribution = AttributionInfo.Capture("newsletter", "email", "spring-sale", null, null, null);

        var user = FlowOSUser.CreatePlatformUser("owner@example.com", attribution);

        Assert.Equal(attribution, user.Attribution);
    }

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

    // #2583 — the chosen facet belongs to the person, so it outlives the circuit that chose it.
    [Fact]
    public void NewUser_WearsNoFacetYet()
    {
        var user = FlowOSUser.CreatePlatformUser("nina@example.com");

        Assert.Null(user.ActiveFacetRole);
    }

    [Theory]
    [InlineData(FlowOSRoles.Student)]
    [InlineData(FlowOSRoles.Teacher)]
    [InlineData(FlowOSRoles.Host)]
    public void SetActiveFacet_RemembersTheFacetChosen(string facet)
    {
        var user = FlowOSUser.CreatePlatformUser("nina@example.com");

        user.SetActiveFacet(facet);

        Assert.Equal(facet, user.ActiveFacetRole);
    }

    // A platform role is authorisation, not a hat. There is no PlatformAdmin shell to render, and a
    // stored one would ask the switcher for a facet that does not exist.
    [Theory]
    [InlineData(FlowOSRoles.PlatformAdmin)]
    [InlineData("NotARole")]
    public void SetActiveFacet_RefusesAnythingThatIsNotAFacet(string notAFacet)
    {
        var user = FlowOSUser.CreatePlatformUser("nina@example.com");

        var ex = Assert.Throws<InvalidOperationException>(() => user.SetActiveFacet(notAFacet));

        Assert.Equal("user.invalid_facet", ex.Message);
        Assert.Null(user.ActiveFacetRole);
    }
}
