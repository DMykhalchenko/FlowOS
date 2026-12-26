// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// #7323 / D14-P1 — the deadline shown as «Оплатіть до …» and used to sort «Потребує дії» (D14-H2).
//
// The rule (INV-PAY-025; owner C-1, 2026-10-17):
//   * Required + something owed + class not yet started → the class start MINUS 30 MINUTES (the seat is released when the online
//     attempt lapses, #9065: the only seat policy there is). That is the lower bound of the
//     waitlist offer window (D50-S2): a seat freed at the deadline can still be offered on from the queue, which a
//     deadline at the start itself would leave no time for. A class that starts in less than 30 minutes cannot have
//     its deadline at a moment that is already past, so it falls back to the class start.
//   It is a ceiling, not a promise: an online attempt that lapses earlier still ends the action through
//   PaymentExpired. The attempt's own lapse is NOT folded in, because no attempt exists yet when the obligation arises.
//   * The class has an auto-cancel rule (D52-B1) and its check is still ahead → the CHECK moment (owner 2026-12-25, #13513): pay before the class is
//     either called off or confirmed, not for a class that may already be gone. A booking made after the check keeps the rule above.
//   * Optional / Off → no deadline. An unpaid booking is a legal state there (pay at the studio), so a
//     «pay by» line would invent an obligation the studio never imposed.
//   * Nothing owed (free, membership visit, trial) or a class that has already started → no deadline.
public static class OrderPayBy
{
    // The lower bound of the waitlist offer window (D50-S2): the least time a freed seat is still worth offering.
    public static readonly TimeSpan ReleaseLeadTime = TimeSpan.FromMinutes(30);

    public static DateTimeOffset? For(
        PaymentTimingPolicy policy,
        long amountDueKopecks,
        DateTimeOffset classStartUtc,
        DateTimeOffset now,
        DateTimeOffset? autoCancelCheckUtc = null)
    {
        if (policy != PaymentTimingPolicy.Required || amountDueKopecks <= 0 || classStartUtc <= now)
            return null;

        if (autoCancelCheckUtc is { } check && check > now)
            return check;

        var beforeStart = classStartUtc - ReleaseLeadTime;
        return beforeStart > now ? beforeStart : classStartUtc;
    }
}
