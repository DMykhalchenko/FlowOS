// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;

/// <summary>#6776. Either side is this person's own data — the recommender who wrote it, or the practitioner it names.</summary>
public sealed class CollaborationRecommendationEmptinessProbe : IEmptinessProbe
{
    private readonly RelationshipsDbContext _db;

    public CollaborationRecommendationEmptinessProbe(RelationshipsDbContext db) => _db = db;

    public string SourceName => "Relationships.CollaborationRecommendation";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.CollaborationRecommendations
            .AnyAsync(r => r.RecommenderId == actorId || r.PractitionerId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
