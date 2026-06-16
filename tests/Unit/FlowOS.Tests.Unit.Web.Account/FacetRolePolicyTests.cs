using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Admin;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class FacetRolePolicyTests
{
    [Theory]
    [InlineData(FlowOSRoles.Host, true)]
    [InlineData(FlowOSRoles.Teacher, false)]
    [InlineData(FlowOSRoles.Student, false)]
    [InlineData(FlowOSRoles.PlatformOwner, false)]
    [InlineData(FlowOSRoles.PlatformAdmin, false)]
    public void CanManageTenantIntegrations_OnlyHostFacet(string role, bool expected)
    {
        var principal = BuildPrincipal(role);
        Assert.Equal(expected, TenantIntegrationAdminEndpoints.CanManageTenantIntegrations(principal));
    }

    [Fact]
    public void CanManageTenantIntegrations_AnonymousDenied()
    {
        Assert.False(TenantIntegrationAdminEndpoints.CanManageTenantIntegrations(new ClaimsPrincipal()));
    }

    [Fact]
    public void FlowOSRoles_HostStaff_NotInFacetRoles_AntiGamingInvariant()
    {
        // Host staff (Receptionist) are not a role — they act as agents of the Host.
        // This ensures no code path can assign an independent "HostStaff" confirmation role
        // that would allow fabricating presence without the real Teacher/Student participants.
        Assert.DoesNotContain("Receptionist", FlowOSRoles.FacetRoles);
        Assert.DoesNotContain("HostStaff", FlowOSRoles.FacetRoles);
        Assert.Equal(3, FlowOSRoles.FacetRoles.Count);
    }

    private static ClaimsPrincipal BuildPrincipal(string role)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, role),
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }
}
