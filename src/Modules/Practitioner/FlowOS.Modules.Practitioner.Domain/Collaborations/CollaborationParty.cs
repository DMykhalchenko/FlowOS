// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Practitioner.Domain.Collaborations;

/// <summary>
/// Who is acting on a collaboration, as their OWN identity — never as a claim about which party they are.
/// </summary>
/// <remarks>
/// The caller hands over the identities they actually hold (their platform actor id, and the tenant they
/// administer, either of which may be absent) and <see cref="StudioCollaboration"/> decides which party —
/// if either — that makes them. A caller cannot assert "I am the studio": the aggregate compares against
/// its own <c>TenantId</c>/<c>PractitionerActorId</c>, so a forged claim resolves to no party and is
/// refused (#5505). One person can legitimately be both, when a practitioner also hosts the studio.
/// </remarks>
public readonly record struct CollaborationParty
{
    private CollaborationParty(PlatformActorId? actorId, TenantId? tenantId)
    {
        ActorId = actorId;
        TenantId = tenantId;
    }

    public PlatformActorId? ActorId { get; }
    public TenantId? TenantId { get; }

    public static CollaborationParty Practitioner(PlatformActorId actorId) => new(actorId, null);

    public static CollaborationParty Studio(TenantId tenantId) => new(null, tenantId);

    /// <summary>Both identities a signed-in caller may hold; either may be null.</summary>
    public static CollaborationParty Caller(PlatformActorId? actorId, TenantId? tenantId) => new(actorId, tenantId);
}
