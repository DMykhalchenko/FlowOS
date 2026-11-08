// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Feedback;

// What the sender says the message is (DEC-322, DEC-328 D38-F1): Помилка · Скарга · Ідея. Duplicate is the operator's, never the
// sender's — a message the operator folds into an earlier one. Unspecified is every message sent before the type existed and any
// caller that does not ask for one.
//
// Persisted as a STRING (PlatformDbContext: .HasConversion<string>().HasMaxLength(32)), the same as FeedbackSubmissionStatus —
// neither member order nor ordinal values reach the database, so adding one is additive and reordering is harmless.
public enum FeedbackKind
{
    Unspecified,
    Bug,
    Complaint,
    Idea,
    Duplicate,
}
