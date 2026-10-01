// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications;

// Where a collaboration-recommendation notification lands. These are the EXISTING surfaces on which either side can
// already start a collaboration (#4785, #5544) — the notification opens the door, it does not carry a form. #6780
// owns the pre-fill and the Dismiss key on the destination and checks these routes again; changing one is a change
// here and nowhere else.
internal static class CollaborationRecommendationRoutes
{
    // A practitioner is told a studio was recommended to them: the page where their collaborations live.
    public const string ForPractitionerRecipient = "/practitioner/collaborations";

    // A studio's host is told a practitioner was recommended: the practitioner's public page, where a studio viewer
    // already has the invite key. A practitioner whose slug no longer resolves leaves the directory as the nearest
    // honest landing.
    public static string ForStudioRecipient(string? practitionerSlug)
        => string.IsNullOrWhiteSpace(practitionerSlug) ? "/practitioners" : $"/p/{practitionerSlug}";
}
