// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Privacy;

// Persisted as a STRING (PlatformDbContext: .HasConversion<string>().HasMaxLength(32)), so neither the
// order of these members nor their ordinal values reach the database — adding one is additive and
// reordering is harmless. A future member must still fit in 32 characters.
//
// Self-service Cancelled is still out of scope: #3860 gave the request the operator-driven terminal
// states it needs to be fulfilled by a human, not a way for the requester to withdraw it.
public enum PrivacyRequestStatus
{
    Requested,
    Completed,
    Rejected,
    // DEC-326 (#7594): the person withdrew an account-deletion request before the spaces were told. Appended — the status is stored by name.
    Cancelled,
}
