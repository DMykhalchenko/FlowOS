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
    // above, which is the ADMIN-facing arrival alert — these four are addressed to the person who wrote the
    // feedback, not to whoever holds a platform admin role. Received/InProgress/IssueCreated are non-terminal;
    // Reviewed is the terminal "resolved with no linked issue" note, after which SubmittedBy is cleared. The
    // "released" note for a linked-issue submission is derived and rides #6976, so it is not keyed here yet.
    public const string Received = "platform.feedback_received";
    public const string InProgress = "platform.feedback_in_progress";
    public const string IssueCreated = "platform.feedback_issue_created";
    public const string Reviewed = "platform.feedback_reviewed";
}
