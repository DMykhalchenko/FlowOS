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

    // #6977 — the SUBMITTER-facing side of the same catalog: an opted-in submitter (FeedbackSubmission.
    // SubmittedBy, DEC-160) is told in-app as their feedback is addressed. Distinct from SubmissionCaptured
    // above, which is the ADMIN-facing arrival alert — these are addressed to the person who wrote the
    // feedback, not to whoever holds a platform admin role. Received/InProgress/IssueCreated are non-terminal;
    // Reviewed and Released are terminal, each clearing SubmittedBy once delivered: Reviewed for a submission
    // resolved with no linked issue, Released for a linked-issue submission whose issue shipped in a published
    // release window (derived from #6976's ReleaseNotePublished, matched by LinkedIssueNumber — the #6977
    // released leg).
    public const string Received = "platform.feedback_received";
    public const string InProgress = "platform.feedback_in_progress";
    public const string IssueCreated = "platform.feedback_issue_created";
    public const string Reviewed = "platform.feedback_reviewed";
    public const string Released = "platform.feedback_released";

    // #7586 layer 4 (DEC-322, DEC-328 K-F2) — a platform operator passes a message on to the space it is about, with the sender's tick. Told to the
    // space's hosts, in-app and by e-mail: the text, the number and the TraceId, never the sender's contact.
    public const string HandedOver = "platform.feedback_handed_over";
}
