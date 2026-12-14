// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Accounts;

// Persisted as a string. Self carries no due process; Security acts first and is reviewed after, Complaint is
// decided only after the developer could answer (app-misconduct-report-spec.md §4).
public enum DeveloperSuspensionKind
{
    Self = 0,
    Security = 1,
    Complaint = 2,
}
