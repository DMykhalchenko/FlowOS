// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Feedback;

// Raised when feedback is sent through the /feedback form (#4153). Carries everything a notification
// consumer needs so it never has to re-fetch the row it was just told about (same lesson as
// ConversionLeadCaptured widening under #3727 — a narrower event with zero subscribers is silently unread).
//
// #6977 — SubmittedBy rides every feedback event, not the Captured one alone, so the submitter-facing
// in-app handlers resolve "who to tell" straight off the event. Null for every anonymous submission and
// every authenticated one that did not opt in (DEC-160) — the handler then does nothing, silently.
public sealed record FeedbackSubmissionCaptured(
    FeedbackSubmissionId SubmissionId,
    string? Name,
    Email? Email,
    string Message,
    DateTimeOffset SubmittedAtUtc,
    PlatformActorId? SubmittedBy);

// #6977 — an operator took a New message into work (FeedbackSubmission.Start). The opted-in submitter hears
// "your feedback is in progress".
public sealed record FeedbackSubmissionStarted(
    FeedbackSubmissionId SubmissionId, PlatformActorId? SubmittedBy);

// #6977 — an operator linked the message to the FlowOS issue it became (FeedbackSubmission.LinkIssue with a
// non-null number). The opted-in submitter hears "an issue was created for your feedback" — a generic note
// that deliberately does NOT carry the internal issue number: an end user has no use for the product's own
// tracking number and it should not leak into their inbox. Clearing the link (a null number) raises nothing —
// there is no "un-created" to tell anyone about.
public sealed record FeedbackIssueLinked(
    FeedbackSubmissionId SubmissionId, PlatformActorId? SubmittedBy);

// #6977 — the message was Resolved with NO linked issue: terminal today (answered / no change / declined),
// since "released" is derived only for a linked issue and rides #6976. This is the end of the line for a
// no-issue submission, so the opted-in submitter hears "your feedback has been reviewed" and the handler
// then clears SubmittedBy (MarkSubmitterNotified) — the minimisation DEC-160 requires. A Resolve WITH a
// linked issue raises nothing here: that submitter keeps SubmittedBy for #6976's release notification.
public sealed record FeedbackSubmissionResolvedWithoutIssue(
    FeedbackSubmissionId SubmissionId, PlatformActorId? SubmittedBy);
