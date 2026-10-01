// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// RecommenderId comes from the authenticated principal at the call site, never from a payload a caller composes.
public sealed record RecommendCollaborationCommand(
    PlatformActorId RecommenderId,
    RecommendationDirection Direction,
    PlatformActorId PractitionerId,
    TenantId StudioId,
    string? Note);

// TRC-COLLAB-RECOMMEND-001 (#6775). The checks that span more than one recommendation, or more than one aggregate,
// live here because no single CollaborationRecommendation can see them.
public sealed class RecommendCollaborationHandler
{
    // INV-REL-012. Small on purpose, like INV-REL-010: an open recommendation is something a person is asked to
    // consider, and three unanswered ones to the same recipient is already a lot to ask.
    public const int MaxOpenRecommendationsPerRecipient = 3;

    private readonly ICollaborationRecommendationRepository _recommendations;
    private readonly IEdgeRepository _edges;
    private readonly IStudioCollaborationProbe _collaborations;
    private readonly TimeProvider _clock;

    public RecommendCollaborationHandler(
        ICollaborationRecommendationRepository recommendations,
        IEdgeRepository edges,
        IStudioCollaborationProbe collaborations,
        TimeProvider? clock = null)
    {
        _recommendations = recommendations;
        _edges = edges;
        _collaborations = collaborations;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<CollaborationRecommendationId> HandleAsync(RecommendCollaborationCommand command, CancellationToken cancellationToken)
    {
        // INV-REL-011's gate (owner, #6771): the recommender must follow BOTH sides. A follow of a studio can only
        // exist for a studio that exists, so this one check also answers "is there such a target" — and a
        // practitioner's block is folded in. All of it answers with ONE code, so a refusal reveals neither a block
        // nor which ids are real. The block runs practitioner → recommender, as FollowBlock.Open records it; a
        // studio has no will and cannot block (ADR-0016).
        var followsStudio = await _edges
            .IsFollowingAsync(command.RecommenderId, FollowedRef.ForStudio(command.StudioId), cancellationToken).ConfigureAwait(false);
        var followsPractitioner = await _edges
            .IsFollowingAsync(command.RecommenderId, FollowedRef.ForActor(command.PractitionerId), cancellationToken).ConfigureAwait(false);
        var block = await _edges
            .FindFollowBlockAsync(command.PractitionerId, command.RecommenderId, cancellationToken).ConfigureAwait(false);
        if (!followsStudio || !followsPractitioner || block is not null)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.RecommendationUnavailable);

        // A pending invitation answers like "no relationship": it is not public, and a distinct answer would tell a
        // follower of both sides that one exists (review of #6785). Only an established collaboration — which the
        // studio's roster already shows — gets its own code.
        var liveness = await _collaborations
            .GetLivenessAsync(command.StudioId, command.PractitionerId, cancellationToken).ConfigureAwait(false);
        if (liveness == StudioCollaborationLiveness.Invited)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.RecommendationUnavailable);
        if (liveness == StudioCollaborationLiveness.Established)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.AlreadyCollaborating);

        // A Dismissed row answers here too, with the duplicate code: the permanent block must not be disclosed.
        if (await _recommendations
                .HasOpenOrDismissedAsync(command.RecommenderId, command.Direction, command.StudioId.Value, command.PractitionerId, cancellationToken)
                .ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.DuplicateRecommendation);

        var recipientId = command.Direction == RecommendationDirection.StudioToPractitioner
            ? command.PractitionerId.Value
            : command.StudioId.Value;
        var open = await _recommendations
            .CountOpenToRecipientAsync(command.RecommenderId, command.Direction, recipientId, cancellationToken).ConfigureAwait(false);
        if (open >= MaxOpenRecommendationsPerRecipient)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.TooManyOpenRecommendations);

        var recommendation = CollaborationRecommendation.Recommend(
            command.RecommenderId, command.Direction, command.PractitionerId, command.StudioId, command.Note, _clock.GetUtcNow());

        await _recommendations.AddAsync(recommendation, cancellationToken).ConfigureAwait(false);
        await _recommendations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return recommendation.Id;
    }
}
