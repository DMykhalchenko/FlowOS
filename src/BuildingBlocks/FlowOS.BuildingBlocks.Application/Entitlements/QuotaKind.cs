// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Entitlements;

// What a plan caps, by count (DEC-221 item 3, DEC-231). Persisted by nothing — it is a question asked of
// IPlanQuotaQuery — but the numbers are written out and append-only all the same, because a value that
// is ever stored or logged by ordinal must not be silently relabelled by an insertion (AGENTS.md).
public enum QuotaKind
{
    // How many halls a studio may offer for rent at once (Leasing counts its RentalTerms with IsRentable).
    RentableHalls = 0,

    // How many online classes a subject may hold in a week, Monday to Sunday in the owner's zone (D17-Q1,
    // DEC-231: a WEEK, not a month). Scheduling counts its Online slots.
    OnlineClassesPerWeek = 1,
}
