// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.RentCharges;

// Persisted by ORDINAL, so this enum is APPEND-ONLY and every value carries its number (AGENTS.md):
// inserting one would silently relabel rows already written.
//
// `Overdue` is deliberately absent (DEC-096). Overdue is a READING of Due plus a date, not a fact
// anything writes — storing it would need a background job that can disagree with the clock, the same
// reason ADR-0017 stores no paid-state.
public enum RentChargeStatus
{
    Due = 0,

    // The LANDLORD attests the money arrived. FlowOS never moves it (DEC-096), so a settled charge
    // means exactly that attestation and nothing the platform observed.
    Settled = 1,

    // The landlord forgives the charge — the 100% case of a discount, the shape DEC-094 chose for a
    // related party rather than a new status per exemption.
    Waived = 2,

    // The occurrence never happened, so nothing was ever owed.
    Cancelled = 3,
}
