// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// Carries the recommender's PlatformActorId, never a snapshot of their name: the name is resolved when the
// notification is rendered, so a later rename or erasure is respected (#6771 decision 2). StudioId is a Guid for the
// same reason the aggregate holds one — a TenantId-typed member is what PlatformScopeInvariantTests forbids.
public sealed record CollaborationRecommended(
    CollaborationRecommendationId RecommendationId,
    PlatformActorId RecommenderId,
    RecommendationDirection Direction,
    PlatformActorId PractitionerId,
    Guid StudioId,
    string? Note,
    DateTimeOffset OccurredAtUtc);
