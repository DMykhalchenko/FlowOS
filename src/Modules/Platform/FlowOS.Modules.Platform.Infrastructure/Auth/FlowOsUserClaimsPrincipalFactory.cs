// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Auth;

// Adds the tenant_id claim so tenant-scoped authorization and the workspace shell can
// resolve the active studio. Role claims are already emitted by the base factory.
internal sealed class FlowOsUserClaimsPrincipalFactory
    : UserClaimsPrincipalFactory<FlowOSUser, FlowOSRole>
{
    // Mirrors FlowOS.Web.Components.FlowClaimTypes.TenantIdSnakeCase (internal to the Web assembly).
    private const string TenantIdClaimType = "tenant_id";

    public FlowOsUserClaimsPrincipalFactory(
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        IOptions<IdentityOptions> options)
        : base(userManager, roleManager, options)
    {
    }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(FlowOSUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        // PlatformActorId = the user's Identity GUID; read by practitioner pages and the space switcher
        // without requiring a DB round-trip on every request.
        identity.AddClaim(new Claim("platform_actor_id", user.Id.ToString()));

        if (user.TenantId is { } tenantId)
            identity.AddClaim(new Claim(TenantIdClaimType, tenantId.ToString()));

        return identity;
    }
}
