// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #5889 — the ledger's last line of defence: both rails fix the amount server-side today, so a
// mismatch should never occur, and if one does nothing outside FlowOS can catch it (the studio's payout
// aggregates all acquiring with no per-payment detail). A callback that does not carry an amount is not
// a mismatch — absence is unknown, not different.
public static class ProviderReportedAmount
{
    public static bool Differs(long expectedKopecks, long? reportedKopecks) =>
        reportedKopecks is { } reported && reported != expectedKopecks;

    // LiqPay reports `amount` as a decimal number of hryvnias.
    public static long? FromHryvnias(decimal hryvnias) => (long)Math.Round(hryvnias * 100m, MidpointRounding.AwayFromZero);

    // Records the discrepancy on a row that has just settled and raises an Error, which pages the
    // incidents topic. Applied only to a row in a state MarkRefundOwed accepts; on any other it logs only.
    public static void Flag(Payment payment, long? reportedKopecks, DateTimeOffset now, ILogger logger, string providerRef)
    {
        if (!Differs(payment.AmountKopecks, reportedKopecks))
            return;

        logger.LogError(
            "Provider callback for {ProviderRef} reported {ReportedKopecks} kopecks but payment {PaymentId} was minted for {ExpectedKopecks}; settlement recorded, flagged as {Reason}.",
            providerRef, reportedKopecks, payment.Id, payment.AmountKopecks, RefundOwedReason.AmountMismatch);

        if (payment.Status is PaymentStatus.Completed or PaymentStatus.Accepted)
            payment.MarkRefundOwed(RefundOwedReason.AmountMismatch, now);
    }
}
