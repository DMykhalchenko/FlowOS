// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;

/// <summary>
/// #6078. <c>FollowerId</c> is the only actor-typed field (ADR-0016: what is followed is a
/// <c>FollowedRef</c>, not necessarily an actor) — probes the follower side only. An unfollow the person made counts too (DEC-457).
/// </summary>
public sealed class FollowEdgeEmptinessProbe : IEmptinessProbe
{
    private readonly RelationshipsDbContext _db;

    public FollowEdgeEmptinessProbe(RelationshipsDbContext db) => _db = db;

    public string SourceName => "Relationships.FollowEdge";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.FollowEdges
            .AnyAsync(e => e.FollowerId == actorId, cancellationToken)
            .ConfigureAwait(false)
            || await _db.FollowRefusals.AnyAsync(e => e.FollowerId == actorId, cancellationToken).ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
