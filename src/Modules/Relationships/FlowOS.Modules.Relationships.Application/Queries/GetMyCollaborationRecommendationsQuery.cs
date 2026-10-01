// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// The recommender's OWN recommendations, newest first — how a student sees the status of what they sent. The
// recipient has no list: notification only, no inbox (#6771 decision 5).
public sealed record GetMyCollaborationRecommendationsQuery(PlatformActorId RecommenderId);

public sealed class GetMyCollaborationRecommendationsHandler
{
    private readonly ICollaborationRecommendationRepository _recommendations;

    public GetMyCollaborationRecommendationsHandler(ICollaborationRecommendationRepository recommendations)
        => _recommendations = recommendations;

    public async Task<IReadOnlyList<CollaborationRecommendationDto>> HandleAsync(
        GetMyCollaborationRecommendationsQuery query, CancellationToken cancellationToken)
    {
        var rows = await _recommendations.GetForRecommenderAsync(query.RecommenderId, cancellationToken).ConfigureAwait(false);
        return [.. rows.OrderByDescending(r => r.RecommendedAtUtc).Select(CollaborationRecommendationDto.From)];
    }
}
