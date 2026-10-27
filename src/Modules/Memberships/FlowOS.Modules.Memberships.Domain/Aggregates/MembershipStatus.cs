// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.Aggregates;

// Persisted by ordinal. 3 was Expired: removed in #8655 (expiry is derived from ValidUntil, never stored; no row
// held 3 on staging or prod). Do not reuse 3 for a new value.
public enum MembershipStatus
{
    Active = 1,
    Suspended = 2
}
