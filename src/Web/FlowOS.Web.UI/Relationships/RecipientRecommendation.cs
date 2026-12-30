// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// TRC-COLLAB-RECOMMEND-001 (#6780) — what a recommendation's recipient is shown. The names are resolved when the
// surface opens, never snapshotted (canon): RecommenderName is null when the recommender's profile no longer
// resolves, and the surface then drops the name from the line rather than printing a hole.
public sealed record RecipientRecommendation(
    CollaborationRecommendationId Id,
    RecommendationDirection Direction,
    Guid StudioId,
    string? StudioName,
    string? RecommenderName,
    string? Note,
    DateTimeOffset RecommendedAtUtc,
    Guid PractitionerActorId,
    string? StudioLogoRef = null);
