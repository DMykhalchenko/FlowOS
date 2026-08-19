// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Conversion;

// Persisted as a STRING (PlatformDbContext: .HasConversion<string>().HasMaxLength(32)), matching
// PrivacyRequestStatus — neither member order nor ordinal values reach the database, so adding one is
// additive and reordering is harmless.
public enum ConversionLeadStatus
{
    Unanswered,
    Answered,
    Dismissed,
}
