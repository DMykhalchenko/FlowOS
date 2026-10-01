// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Relationships.Application.Commands;

// Internal sweep — no public command, so it carries no actor.
public sealed record ExpireCollaborationRecommendationsCommand(
    DateTimeOffset Now, int BatchSize = ExpireCollaborationRecommendationsCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 200;
}

// Without this an unanswered recommendation holds the recommender's dedup slot and their cap forever.
public sealed class ExpireCollaborationRecommendationsHandler
{
    private readonly ICollaborationRecommendationRepository _recommendations;
    private readonly ILogger<ExpireCollaborationRecommendationsHandler> _logger;

    public ExpireCollaborationRecommendationsHandler(
        ICollaborationRecommendationRepository recommendations,
        ILogger<ExpireCollaborationRecommendationsHandler> logger)
    {
        _recommendations = recommendations;
        _logger = logger;
    }

    // COMMITTED PER ROW, not once for the batch: one trailing save would roll back every other lapsed row along with
    // the one that lost its race. Returns how many this call actually expired.
    public async Task<int> HandleAsync(ExpireCollaborationRecommendationsCommand command, CancellationToken cancellationToken)
    {
        var due = await _recommendations
            .GetOpenExpiredAsync(command.Now, command.BatchSize, cancellationToken).ConfigureAwait(false);

        var expired = 0;
        foreach (var recommendation in due)
        {
            recommendation.Expire(command.Now);

            if (await _recommendations.TrySaveConcurrentlyAsync(recommendation, cancellationToken).ConfigureAwait(false))
                expired++;
            else
                _logger.LogInformation(
                    "Collaboration recommendation {RecommendationId} was resolved by another writer while the expiry sweep held it; left as resolved.",
                    recommendation.Id);
        }

        return expired;
    }
}
