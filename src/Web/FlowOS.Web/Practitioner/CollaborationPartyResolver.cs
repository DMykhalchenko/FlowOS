// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Web.Components;

namespace FlowOS.Web.Practitioner;

/// <summary>
/// Turns a signed-in principal into the identities it actually holds, for a collaboration transition (#5505).
/// </summary>
/// <remarks>
/// Both surfaces that can end a collaboration — the HTTP endpoint and the studio's instructor roster — build
/// the acting party HERE, so neither can widen the rule by accident. The tenant identity is granted only
/// alongside the <c>Host</c> role: a tenant claim on its own belongs to anyone the studio signed in, and
/// «Host staff are NOT a facet and NOT a role; they act as agents of the Host» (<see cref="FlowOSRoles"/>) —
/// ending a collaboration is the Host's own act, the mirror of the invite it answers, which is likewise
/// Host-gated. Neither identity being present is a legitimate outcome: the aggregate refuses it.
/// </remarks>
internal static class CollaborationPartyResolver
{
    internal static CollaborationParty From(ClaimsPrincipal user)
    {
        PlatformActorId? actorId =
            Guid.TryParse(user.FindFirst(FlowClaimTypes.PlatformActorId)?.Value, out var actor)
                ? new PlatformActorId(actor)
                : null;

        TenantId? tenantId =
            user.IsInRole(FlowOSRoles.Host)
            && Guid.TryParse(user.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value, out var tenant)
                ? new TenantId(tenant)
                : null;

        return CollaborationParty.Caller(actorId, tenantId);
    }
}
