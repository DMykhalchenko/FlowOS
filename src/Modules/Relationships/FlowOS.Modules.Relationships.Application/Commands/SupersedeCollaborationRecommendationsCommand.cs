// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Relationships.Application.Commands;

// Raised when a studio and a practitioner become a live collaboration, by any route. Internal — the consumer of the
// collaboration events (#6776) calls it; it carries no actor.
public sealed record SupersedeCollaborationRecommendationsCommand(Guid StudioId, PlatformActorId PractitionerId);

public sealed class SupersedeCollaborationRecommendationsHandler
{
    private readonly ICollaborationRecommendationRepository _recommendations;
    private readonly TimeProvider _clock;
    private readonly ILogger<SupersedeCollaborationRecommendationsHandler> _logger;

    public SupersedeCollaborationRecommendationsHandler(
        ICollaborationRecommendationRepository recommendations,
        ILogger<SupersedeCollaborationRecommendationsHandler> logger,
        TimeProvider? clock = null)
    {
        _recommendations = recommendations;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
    }

    // Committed per row, like the expiry sweep, and for the same reason. Returns how many it closed.
    public async Task<int> HandleAsync(SupersedeCollaborationRecommendationsCommand command, CancellationToken cancellationToken)
    {
        var open = await _recommendations
            .GetOpenForPairAsync(command.StudioId, command.PractitionerId, cancellationToken).ConfigureAwait(false);

        var now = _clock.GetUtcNow();
        var superseded = 0;
        foreach (var recommendation in open)
        {
            recommendation.Supersede(now);

            if (await _recommendations.TrySaveConcurrentlyAsync(recommendation, cancellationToken).ConfigureAwait(false))
                superseded++;
            else
                _logger.LogInformation(
                    "Collaboration recommendation {RecommendationId} was resolved by another writer while being superseded; left as resolved.",
                    recommendation.Id);
        }

        return superseded;
    }
}
