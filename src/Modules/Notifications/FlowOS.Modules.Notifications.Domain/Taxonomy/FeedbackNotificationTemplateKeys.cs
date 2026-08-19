// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// #4171 — the public /feedback form's submission, told to whoever currently holds a platform admin role.
// Lives in Domain for the same reason ConversionNotificationTemplateKeys does: the classification catalog
// (NotificationTaxonomy) and the Web handler that dispatches it share one string and cannot drift onto
// different ones, and an unregistered key fails silently rather than loudly (Operational/Normal plus a
// generic in-app title).
public static class FeedbackNotificationTemplateKeys
{
    public const string SubmissionCaptured = "platform.feedback_submission_captured";
}
