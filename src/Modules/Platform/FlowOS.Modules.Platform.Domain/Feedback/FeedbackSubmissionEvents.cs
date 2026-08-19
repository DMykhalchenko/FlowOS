// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;

namespace FlowOS.Modules.Platform.Domain.Feedback;

// Raised when an anonymous visitor sends feedback through the public /feedback form (#4153). Carries
// everything a notification consumer needs so it never has to re-fetch the row it was just told about
// (same lesson as ConversionLeadCaptured widening under #3727 — a narrower event with zero subscribers
// is silently unread).
public sealed record FeedbackSubmissionCaptured(
    FeedbackSubmissionId SubmissionId, string? Name, Email? Email, string Message, DateTimeOffset SubmittedAtUtc);
