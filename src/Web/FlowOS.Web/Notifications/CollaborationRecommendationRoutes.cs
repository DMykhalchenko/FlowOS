// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Feed;

namespace FlowOS.Web.Notifications;

// Where a collaboration-recommendation notification lands (#6780). Both are EXISTING surfaces on which either side
// can already start a collaboration (#4785, #5544) — the link opens the door and names the recommendation, it
// carries no form. The `recommendation` query value is read by the destination, which resolves it for the viewer and
// shows nothing at all when it is not theirs or no longer Open (canon: PractitionerDetail → «Порадити»).
internal static class CollaborationRecommendationRoutes
{
    public const string RecommendationQueryName = "recommendation";

    // A practitioner is told a studio was recommended to them: the page where they ask a studio for a place.
    public static string ForPractitionerRecipient(Guid recommendationId)
        => $"/practitioner/find-space?{RecommendationQueryName}={recommendationId}";

    // A studio's host is told a practitioner was recommended: «Практики», with that person's sheet open — the sheet
    // where the studio viewer's invite key already is. `?group=` also switches a Host to the studio facet.
    public static string ForStudioRecipient(Guid practitionerActorId, Guid recommendationId)
        => $"/me/feed?group={FeedGroupPolicy.PractitionersId}&item={practitionerActorId}&{RecommendationQueryName}={recommendationId}";
}
