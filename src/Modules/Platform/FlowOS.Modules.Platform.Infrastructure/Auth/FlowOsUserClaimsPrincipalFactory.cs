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

    // #5137 — mirrors FlowOS.Web.Components.FlowClaimTypes.PhoneConfirmed.
    private const string PhoneConfirmedClaimType = "phone_confirmed";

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

        // #5137 — emitted ONLY when confirmed, so its ABSENCE is the gated state. That direction is
        // deliberate and is the whole reason a claim is safe here at all.
        //
        // The phone is the account identifier (DEC-116 (ruling 3 is DEC-117's)) and is confirmed by a Telegram webhook — a
        // DIFFERENT request from the person's own circuit, which therefore cannot re-issue their cookie.
        // So this claim is stale for exactly as long as it takes them to come back from Telegram, and a
        // gate that trusted it to RELEASE would hold someone who has already satisfied it, showing them
        // an exit that looks pressed and does nothing.
        //
        // Absent-means-gated makes every staleness err toward holding, never toward letting through, and
        // the release decision belongs to a real read + RefreshSignInAsync on the settings surface — see
        // docs/ui/pages/me/settings/spec.md. Claim answers "hold?"; the database answers "release?".
        if (user.PhoneNumberConfirmed)
            identity.AddClaim(new Claim(PhoneConfirmedClaimType, "true"));

        return identity;
    }
}
