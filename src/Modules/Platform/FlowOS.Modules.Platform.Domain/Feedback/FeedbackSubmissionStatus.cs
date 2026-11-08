// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Feedback;

// Persisted as a STRING (PlatformDbContext: .HasConversion<string>().HasMaxLength(32)), matching
// ConversionLeadStatus — neither member order nor ordinal values reach the database, so adding one is
// additive and reordering is harmless.
public enum FeedbackSubmissionStatus
{
    New,
    InProgress,
    Resolved,
    // «У плані» (D37-F1): an operator has linked an issue to the message, so it is going to be done. Comes from LinkIssue, never from a
    // command of its own — a plan without an issue is only a wish.
    Planned,
}
