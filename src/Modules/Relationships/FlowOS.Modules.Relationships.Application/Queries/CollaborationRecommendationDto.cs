// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record CollaborationRecommendationDto(
    CollaborationRecommendationId Id,
    RecommendationDirection Direction,
    PlatformActorId PractitionerId,
    Guid StudioId,
    string? Note,
    RecommendationStatus Status,
    DateTimeOffset RecommendedAtUtc,
    DateTimeOffset? ResolvedAtUtc)
{
    public static CollaborationRecommendationDto From(CollaborationRecommendation r)
        => new(r.Id, r.Direction, r.PractitionerId, r.StudioId, r.Note, r.Status, r.RecommendedAtUtc, r.ResolvedAtUtc);
}
