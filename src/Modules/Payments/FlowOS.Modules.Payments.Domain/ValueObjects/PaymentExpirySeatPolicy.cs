// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// #3639 / owner ruling 2026-08-05 — what an expired ONLINE payment does to the seat it was reserving.
// Meaningful only when the tenant's PaymentTimingPolicy is Required: under Off/Optional an unpaid
// booking is a legal state (the student may still pay at the studio), so an expired online attempt
// must never cost them the seat regardless of this setting.
//
// ReleaseOnExpiry is the default because an unpaid-but-held seat is invisible: the studio only learns
// of it by counting the roster by eye, by which point the people who would have taken it are gone. Of
// the three, it is the least reversible one way (a lost visitor does not come back) and the most
// reversible the other (a released seat can be rebooked).
public enum PaymentExpirySeatPolicy
{
    ReleaseOnExpiry = 0,
    HoldUntilClassStart = 1,
    NotifyHostOnly = 2,
}
