using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Contact;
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

    // #2681 — these three moved here from PractitionerProfileTests, where they guarded an avatar hanging off
    // the ROLE. The face is the person's, so its guards are the person's; the assertions are the same ones,
    // asked of the aggregate that now owns the answer.
    [Fact]
    public void SetAvatar_SetsReference()
    {
        var user = FlowOSUser.CreatePlatformUser("olena@example.com");

        user.SetAvatar("p.actor.image");

        Assert.Equal("p.actor.image", user.AvatarRef);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SetAvatar_EmptyRef_Throws(string empty)
    {
        var user = FlowOSUser.CreatePlatformUser("olena@example.com");

        var ex = Assert.Throws<InvalidOperationException>(() => user.SetAvatar(empty));

        Assert.Equal("user.avatar_ref_required", ex.Message);
        Assert.Null(user.AvatarRef);
    }

    [Fact]
    public void ClearAvatar_RemovesReference()
    {
        var user = FlowOSUser.CreatePlatformUser("olena@example.com");
        user.SetAvatar("p.actor.image");

        user.ClearAvatar();

        Assert.Null(user.AvatarRef);
    }

    // #4789 — additive-only, unverified. No presence requirement anywhere: a new user starts with none.
    [Fact]
    public void NewUser_HasNoSocialMediaLink()
    {
        var user = FlowOSUser.CreatePlatformUser("olena@example.com");

        Assert.Null(user.SocialMediaLink);
    }

    [Fact]
    public void SetSocialMediaLink_SetsTheLink()
    {
        var user = FlowOSUser.CreatePlatformUser("olena@example.com");
        Assert.True(SocialMediaLink.TryCreate("https://instagram.com/olena", out var link));

        user.SetSocialMediaLink(link);

        Assert.Equal(link, user.SocialMediaLink);
    }

    [Fact]
    public void ClearSocialMediaLink_RemovesTheLink()
    {
        var user = FlowOSUser.CreatePlatformUser("olena@example.com");
        Assert.True(SocialMediaLink.TryCreate("https://instagram.com/olena", out var link));
        user.SetSocialMediaLink(link);

        user.ClearSocialMediaLink();

        Assert.Null(user.SocialMediaLink);
    }
}
