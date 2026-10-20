// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-250 D21-K3 — WHEN a class is paid for, as the slot carries it: before (Prepay) or at the desk
// (OnSite). Narrower than the studio-wide Payments `PaymentTimingPolicy {Off, Optional, Required}`, and
// authoritative only for a VENUE-LESS slot — a class with no venue has no desk, so it states its own timing
// (DEC-094 leaves the timing policy with the venue's desk). For a studio/venue slot the studio's
// `PaymentTimingPolicy` governs and this stored value is not consulted; the reader tells the two apart by
// `ScheduleSlot.TenantId.HasValue`.
//
// Persisted as a STRING (see SchedulingDbContext), matching EventType/Format/Owner.Kind — so the ordinal is
// not load-bearing; the numbers are pinned only for readability.
public enum PaymentTiming
{
    Prepay = 0,
    OnSite = 1,
}
