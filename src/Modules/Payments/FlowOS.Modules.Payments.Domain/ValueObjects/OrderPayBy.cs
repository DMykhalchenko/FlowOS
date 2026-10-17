// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// #7323 / D14-P1 — the deadline shown as «Оплатіть до …» and used to sort «Потребує дії» (D14-H2).
//
// The rule (INV-PAY-025; owner C-1, 2026-10-17):
//   * Required + something owed + class not yet started + the seat is RELEASED when the online attempt lapses
//     (PaymentExpirySeatPolicy.ReleaseOnExpiry) → the class start MINUS 30 MINUTES. That is the lower bound of the
//     waitlist offer window (D50-S2): a seat freed at the deadline can still be offered on from the queue, which a
//     deadline at the start itself would leave no time for. A class that starts in less than 30 minutes cannot have
//     its deadline at a moment that is already past, so it falls back to the class start.
//   * Required + something owed + class not yet started + the seat is HELD (HoldUntilClassStart, NotifyHostOnly) →
//     the class start: after it there is nothing left to pay FOR (PaymentReminderSweeper stops there too).
//   It is a ceiling, not a promise: an online attempt that lapses earlier still ends the action through
//   PaymentExpired. The attempt's own lapse is NOT folded in, because no attempt exists yet when the obligation arises.
//   * Optional / Off → no deadline. An unpaid booking is a legal state there (pay at the studio), so a
//     «pay by» line would invent an obligation the studio never imposed.
//   * Nothing owed (free, membership visit, trial) or a class that has already started → no deadline.
public static class OrderPayBy
{
    // The lower bound of the waitlist offer window (D50-S2): the least time a freed seat is still worth offering.
    public static readonly TimeSpan ReleaseLeadTime = TimeSpan.FromMinutes(30);

    public static DateTimeOffset? For(
        PaymentTimingPolicy policy,
        PaymentExpirySeatPolicy seatPolicy,
        long amountDueKopecks,
        DateTimeOffset classStartUtc,
        DateTimeOffset now)
    {
        if (policy != PaymentTimingPolicy.Required || amountDueKopecks <= 0 || classStartUtc <= now)
            return null;

        if (seatPolicy != PaymentExpirySeatPolicy.ReleaseOnExpiry)
            return classStartUtc;

        var beforeStart = classStartUtc - ReleaseLeadTime;
        return beforeStart > now ? beforeStart : classStartUtc;
    }
}
