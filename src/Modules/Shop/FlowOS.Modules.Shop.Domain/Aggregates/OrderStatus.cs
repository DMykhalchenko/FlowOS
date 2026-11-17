// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Shop.Domain.Aggregates;

// Persisted by ORDINAL (the `status` column is an integer): append-only, every value numbered in the source. `Issued` is last on
// purpose — placing it after Confirmed would relabel every stored Cancelled order (D30-K6, DEC-287).
public enum OrderStatus
{
    Pending = 1,
    Confirmed = 2,
    Cancelled = 3,
    Issued = 4,
}
