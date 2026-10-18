using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Leasing;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class FindHallSearcherTests
{
    private static ClaimsPrincipal User(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

    [Fact]
    public void OwnStudios_AreTheHostsOwnTenant()
    {
        var tenant = Guid.NewGuid();
        var user = User(new(ClaimTypes.Role, FlowOSRoles.Host), new(FlowClaimTypes.TenantIdSnakeCase, tenant.ToString()));

        Assert.Equal(tenant, Assert.Single(FindHallSearcher.OwnStudiosOf(user)).Value);
    }

    [Fact]
    public void OwnStudios_AreEmpty_ForATeacher_EvenWithATenantClaim()
    {
        var user = User(new(ClaimTypes.Role, FlowOSRoles.Teacher), new(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()));

        Assert.Empty(FindHallSearcher.OwnStudiosOf(user));
    }

    [Fact]
    public void OwnStudios_AreEmpty_ForAHostWithoutATenantClaim()
        => Assert.Empty(FindHallSearcher.OwnStudiosOf(User(new Claim(ClaimTypes.Role, FlowOSRoles.Host))));

    [Fact]
    public void OwnStudios_AreEmpty_ForAHostWhoseTenantClaimIsNotAGuid()
        => Assert.Empty(FindHallSearcher.OwnStudiosOf(
            User(new Claim(ClaimTypes.Role, FlowOSRoles.Host), new Claim(FlowClaimTypes.TenantIdSnakeCase, "not-a-guid"))));

    [Fact]
    public void Actor_IsReadFromTheClaim()
    {
        var actor = Guid.NewGuid();

        Assert.Equal(actor, FindHallSearcher.ActorOf(User(new Claim(FlowClaimTypes.PlatformActorId, actor.ToString())))!.Value.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    public void Actor_IsNull_WithoutAUsableClaim(string? value)
    {
        var user = value is null ? User() : User(new Claim(FlowClaimTypes.PlatformActorId, value));

        Assert.Null(FindHallSearcher.ActorOf(user));
    }
}
