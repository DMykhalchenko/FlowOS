// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;

namespace FlowOS.Modules.Platform.Domain.Feedback;

// Raised when feedback is sent through the /feedback form (#4153). Carries everything a notification
// consumer needs so it never has to re-fetch the row it was just told about (same lesson as
// ConversionLeadCaptured widening under #3727 — a narrower event with zero subscribers is silently unread).
//
// #6977 / DEC-160 — these events deliberately do NOT carry SubmittedBy (the opt-in submitter reach-back id).
// That one field is personal data the aggregate clears (MarkSubmitterNotified) once the submitter has been
// told, and the outbox is never purged (ADR-0015 — the outbox IS the event log), so a copy in the payload
// would outlive the clear forever and defeat DEC-160's minimisation. The submitter-facing handlers instead
// resolve "who to tell" from the aggregate at handle time (GetFeedbackSubmitterActorQuery). The id never
// widens the admin-facing FeedbackSubmissionCaptured either: its Name/Email/Message are the pre-existing
// anonymous-contact fields the admin alerter needs, a separate concern from the opt-in reach-back id.
public sealed record FeedbackSubmissionCaptured(
    FeedbackSubmissionId SubmissionId,
    string? Name,
    Email? Email,
    string Message,
    DateTimeOffset SubmittedAtUtc);

// #6977 — an operator took a New message into work (FeedbackSubmission.Start). The opted-in submitter hears
// "your feedback is in progress".
public sealed record FeedbackSubmissionStarted(FeedbackSubmissionId SubmissionId);

// #6977 — an operator linked the message to the FlowOS issue it became (FeedbackSubmission.LinkIssue with a
// non-null number). The opted-in submitter hears "an issue was created for your feedback" — a generic note
// that deliberately does NOT carry the internal issue number: an end user has no use for the product's own
// tracking number and it should not leak into their inbox. Clearing the link (a null number) raises nothing —
// there is no "un-created" to tell anyone about.
public sealed record FeedbackIssueLinked(FeedbackSubmissionId SubmissionId);

// #6977 — the message was Resolved with NO linked issue: terminal today (answered / no change / declined),
// since "released" is derived only for a linked issue and rides #6976. This is the end of the line for a
// no-issue submission, so the opted-in submitter hears "your feedback has been reviewed" and the handler
// then clears SubmittedBy (MarkSubmitterNotified) — the minimisation DEC-160 requires. A Resolve WITH a
// linked issue raises nothing here: that submitter keeps SubmittedBy for #6976's release notification.
public sealed record FeedbackSubmissionResolvedWithoutIssue(FeedbackSubmissionId SubmissionId);
