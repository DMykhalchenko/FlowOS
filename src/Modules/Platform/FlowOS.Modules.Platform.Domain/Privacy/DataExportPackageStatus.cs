// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Privacy;

// Persisted as a STRING, the same way its sibling PrivacyRequestStatus is
// (.HasConversion<string>().HasMaxLength(32) — the mapping lands in #4617). Saying which kind of enum
// this is here is not decoration: an ordinal-persisted enum is append-only and silently relabels stored
// rows when a member is inserted, and a reader cannot tell the two kinds apart from the declaration.
// As a string enum, neither the order of these members nor their numbering reaches the database.
//
// There is no Expired member, deliberately. Expiry is a fact about the delivery link and the clock, not
// a state somebody transitions the package into — a status would need a sweeper to stay true, and would
// be wrong in between.
public enum DataExportPackageStatus
{
    Building,
    Built,
    Delivered,
    Failed,
}
