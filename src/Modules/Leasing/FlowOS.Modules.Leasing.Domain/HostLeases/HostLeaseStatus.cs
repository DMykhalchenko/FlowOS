// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HostLeases;

// Persisted by ORDINAL, so append-only, every value carrying its number (AGENTS.md) — the same
// discipline RentChargeStatus follows next door.
//
// Five states, deliberately one fewer than StudioCollaboration's six (DEC-098). The consent half is
// copied on purpose: both answer "has this party agreed", and a reader who knows one lifecycle should
// recognise the other. `Paused` is NOT copied — a collaboration is open-ended, so pausing lets it stand
// idle without terminating it, while a lease already has a natural end in EffectiveToUtc, and suspending
// it early has exactly the effect of ending it now.
//
// `Expired` is absent for the same reason RentCharge has no `Overdue`: whether a lease currently
// authorises anything is `Active` plus the clock, a computed read rather than a fact anything writes.
public enum HostLeaseStatus
{
    Proposed = 0,
    Active = 1,
    Declined = 2,

    // The studio retracts the offer before the practitioner answers.
    Withdrawn = 3,

    Ended = 4,
}
