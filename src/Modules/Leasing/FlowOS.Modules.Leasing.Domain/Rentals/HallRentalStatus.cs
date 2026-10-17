// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.Rentals;

// Persisted by ORDINAL, so append-only, every value carrying its number (AGENTS.md).
public enum HallRentalStatus
{
    Pending = 0,
    Confirmed = 1,
    Declined = 2,
    Cancelled = 3,
}
