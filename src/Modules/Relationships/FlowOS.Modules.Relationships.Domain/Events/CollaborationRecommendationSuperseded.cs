// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record CollaborationRecommendationSuperseded(
    CollaborationRecommendationId RecommendationId,
    PlatformActorId RecommenderId,
    RecommendationDirection Direction,
    PlatformActorId PractitionerId,
    Guid StudioId,
    DateTimeOffset OccurredAtUtc);
