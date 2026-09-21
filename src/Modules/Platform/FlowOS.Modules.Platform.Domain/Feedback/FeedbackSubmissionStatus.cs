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
}
