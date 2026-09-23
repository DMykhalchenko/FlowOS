// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;

/// <summary>#6078. Either side of the edge is this person's own data — the person who blocked (<c>BlockerId</c>) or the person suppressed by it (<c>BlockedId</c>).</summary>
public sealed class FollowBlockEmptinessProbe : IEmptinessProbe
{
    private readonly RelationshipsDbContext _db;

    public FollowBlockEmptinessProbe(RelationshipsDbContext db) => _db = db;

    public string SourceName => "Relationships.FollowBlock";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.FollowBlocks
            .AnyAsync(b => b.BlockerId == actorId || b.BlockedId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
