// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// #7323 / D14-P1 — the deadline shown as «Оплатіть до …» and used to sort «Потребує дії» (D14-H2).
//
// The rule, decided here and recorded in invariants.md:
//   * Required + something owed + class not yet started  → the CLASS START. Under Required the seat is
//     reserved on the promise of online prepay, and after the start there is nothing left to pay FOR
//     (PaymentReminderSweeper already stops there). It is a ceiling, not a promise: an online attempt
//     that lapses earlier still ends the action through PaymentExpired, and the seat policy decides what
//     that costs (PaymentExpirySeatPolicy). The attempt's own lapse is NOT folded in, because at the moment
//     the obligation arises no attempt exists yet to take a lapse from.
//   * Optional / Off → no deadline. An unpaid booking is a legal state there (pay at the studio), so a
//     «pay by» line would invent an obligation the studio never imposed.
//   * Nothing owed (free, membership visit, trial) or a class that has already started → no deadline.
public static class OrderPayBy
{
    public static DateTimeOffset? For(
        PaymentTimingPolicy policy, long amountDueKopecks, DateTimeOffset classStartUtc, DateTimeOffset now)
        => policy == PaymentTimingPolicy.Required && amountDueKopecks > 0 && classStartUtc > now
            ? classStartUtc
            : null;
}
