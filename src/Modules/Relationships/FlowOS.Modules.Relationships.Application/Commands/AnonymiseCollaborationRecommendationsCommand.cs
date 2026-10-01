// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

// Internal — raised when the recommender's account deletion is completed (#6776); carries no actor.
public sealed record AnonymiseCollaborationRecommendationsCommand(PlatformActorId RecommenderId);

public sealed class AnonymiseCollaborationRecommendationsHandler
{
    private readonly ICollaborationRecommendationRepository _recommendations;

    public AnonymiseCollaborationRecommendationsHandler(ICollaborationRecommendationRepository recommendations)
        => _recommendations = recommendations;

    // Idempotent by construction: a redelivered erasure event finds no row still carrying the erased id, because
    // the first delivery replaced it. Returns how many rows this call anonymised.
    public async Task<int> HandleAsync(AnonymiseCollaborationRecommendationsCommand command, CancellationToken cancellationToken)
    {
        var rows = await _recommendations
            .GetTrackedForRecommenderAsync(command.RecommenderId, cancellationToken).ConfigureAwait(false);

        foreach (var row in rows)
            row.AnonymiseRecommender();

        if (rows.Count > 0)
            await _recommendations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count;
    }
}
