// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.RentCharges;

// Persisted as a STRING (see LeasingDbContext), matching ConnectionOwnerKind and SlotOwnerKind — so
// the three subject VOs compare column-for-column when a charge is traced back to the slot it is for.
// A string mapping makes renaming the cost, not reordering; the members are still written in a fixed
// order for readers.
public enum RentPayerKind
{
    Studio,
    Practitioner,
}
