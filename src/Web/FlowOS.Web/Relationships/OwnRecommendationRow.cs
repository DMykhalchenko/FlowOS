// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// One line of «Ваші рекомендації»: the studio (null when it no longer resolves — the row falls back to a localized
// generic, never an id), which way the recommendation went, and the one status word the recommender may know.
public sealed record OwnRecommendationRow(
    RecommendationDirection Direction,
    string? StudioName,
    OwnRecommendationStatus Status,
    DateTimeOffset RecommendedAtUtc);
