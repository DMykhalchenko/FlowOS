// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Audit;

// Persisted as a STRING (see PlatformDbContext), so the numbering below is documentation, not storage —
// but the values are still written out so a later switch to ordinal storage cannot silently relabel rows.
public enum PlatformAdminLookupKind
{
    Phone = 0,
    Email = 1,
    AccountKey = 2,
    DuplicatesReport = 3,
}
