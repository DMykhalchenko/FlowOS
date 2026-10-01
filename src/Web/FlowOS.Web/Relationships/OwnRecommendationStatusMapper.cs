// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// The Web client's half of "the recommender is never told «dismissed»" (PractitionerDetail spec → «Ваші рекомендації»).
// An Open row and a Dismissed one are told apart by nothing but the domain: both read «Sent» until the week is up and
// «Lapsed» after it, so the recommender cannot infer a dismissal from a word changing — or from one not changing.
// The lapse is derived from age rather than read from Status, because a Dismissed row never leaves that state.
public static class OwnRecommendationStatusMapper
{
    public static OwnRecommendationStatus Map(CollaborationRecommendationDto recommendation, DateTimeOffset now)
        => recommendation.Status switch
        {
            RecommendationStatus.Superseded => OwnRecommendationStatus.Collaborating,
            RecommendationStatus.Expired => OwnRecommendationStatus.Lapsed,
            _ => now >= recommendation.RecommendedAtUtc + CollaborationRecommendation.OpenLifetime
                ? OwnRecommendationStatus.Lapsed
                : OwnRecommendationStatus.Sent,
        };
}
