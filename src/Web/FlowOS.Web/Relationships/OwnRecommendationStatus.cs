// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

// What a recommender is allowed to know about their own recommendation (#6771, canon #6778). Deliberately three
// words, not the domain's four: the domain keeps Dismissed as the permanent per-recommender block, and a status that
// said so would disclose the dismissal the duplicate refusal works to hide.
public enum OwnRecommendationStatus
{
    Sent,
    Lapsed,
    Collaborating,
}
