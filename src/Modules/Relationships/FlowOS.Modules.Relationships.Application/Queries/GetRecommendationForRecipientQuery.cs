// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// TRC-COLLAB-RECOMMEND-001 (#6780) — what the recipient's link opens. The recipient has no list (no inbox, #6771
// decision 5): they hold one id, from the notification, and ask about exactly that one.
public sealed record GetRecommendationForRecipientQuery(CollaborationRecommendationId RecommendationId, PlatformActorId ActorId);

public sealed record RecipientRecommendationDto(
    CollaborationRecommendationId Id,
    RecommendationDirection Direction,
    PlatformActorId RecommenderId,
    PlatformActorId PractitionerId,
    Guid StudioId,
    string? Note,
    DateTimeOffset RecommendedAtUtc);

public sealed class GetRecommendationForRecipientHandler
{
    private readonly ICollaborationRecommendationRepository _recommendations;
    private readonly IStudioHostProbe _hosts;
    private readonly TimeProvider _clock;

    public GetRecommendationForRecipientHandler(
        ICollaborationRecommendationRepository recommendations, IStudioHostProbe hosts, TimeProvider? clock = null)
    {
        _recommendations = recommendations;
        _hosts = hosts;
        _clock = clock ?? TimeProvider.System;
    }

    // Null — never an error — for every way the answer is "nothing to show": a missing id, someone else's, one that
    // is no longer Open, one past its lifetime that the sweep has not reached yet. A stale or guessed link must
    // degrade to the plain surface and reveal nothing (canon: PractitionerDetail → «Порадити»).
    public async Task<RecipientRecommendationDto?> HandleAsync(
        GetRecommendationForRecipientQuery query, CancellationToken cancellationToken)
    {
        var r = await _recommendations.FindAsync(query.RecommendationId, cancellationToken).ConfigureAwait(false);
        if (r is null || r.Status != RecommendationStatus.Open || _clock.GetUtcNow() >= r.ExpiresAtUtc)
            return null;

        var addressedToActor = r.RecipientIsPractitioner
            ? r.PractitionerId == query.ActorId
            : await _hosts.IsHostAsync(query.ActorId, new TenantId(r.StudioId), cancellationToken).ConfigureAwait(false);

        return addressedToActor
            ? new RecipientRecommendationDto(r.Id, r.Direction, r.RecommenderId, r.PractitionerId, r.StudioId, r.Note, r.RecommendedAtUtc)
            : null;
    }
}
