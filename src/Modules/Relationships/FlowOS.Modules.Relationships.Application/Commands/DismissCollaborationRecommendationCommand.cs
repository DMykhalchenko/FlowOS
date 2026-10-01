// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// ActorId is the authenticated principal. The recipient is whoever the direction names: the practitioner, or —
// for a studio — any host of it (owner, #6771).
public sealed record DismissCollaborationRecommendationCommand(CollaborationRecommendationId RecommendationId, PlatformActorId ActorId);

public sealed class DismissCollaborationRecommendationHandler
{
    private readonly ICollaborationRecommendationRepository _recommendations;
    private readonly IStudioHostProbe _hosts;
    private readonly TimeProvider _clock;

    public DismissCollaborationRecommendationHandler(
        ICollaborationRecommendationRepository recommendations,
        IStudioHostProbe hosts,
        TimeProvider? clock = null)
    {
        _recommendations = recommendations;
        _hosts = hosts;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(DismissCollaborationRecommendationCommand command, CancellationToken cancellationToken)
    {
        var recommendation = await _recommendations.FindAsync(command.RecommendationId, cancellationToken).ConfigureAwait(false);

        // Missing and "not addressed to you" answer with one code, so an id guess reveals nothing.
        var mayDismiss = recommendation is not null
            && (recommendation.RecipientIsPractitioner
                ? recommendation.PractitionerId == command.ActorId
                : await _hosts.IsHostAsync(command.ActorId, new TenantId(recommendation.StudioId), cancellationToken).ConfigureAwait(false));
        if (recommendation is null || !mayDismiss)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.RecommendationNotFound);

        recommendation.Dismiss(_clock.GetUtcNow());
        await _recommendations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
