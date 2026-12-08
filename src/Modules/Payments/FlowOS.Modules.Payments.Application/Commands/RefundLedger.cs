// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-069-A (#3419) ruling #1 — the "how much of this charge row has been refunded" computation, shared
// between SettleRefundHandler (inline confirmation) and ReconcileStuckRefundsHandler (the reconciliation
// worker's delayed confirmation), so the two paths can never drift on what "fully refunded" means. Not
// Order.OutstandingKopecks: that answers "does the client still owe the studio", a different question —
// see SettlementLine.SettledKopecks, which counts a RefundOwed row as still-received money.
public static class RefundLedger
{
    /// <summary>What a payment would still owe after the bank's figure for its unconfirmed attempt is recorded (#12415); the attempt itself is not yet in the completed rows.</summary>
    public static long LeftAfterRecording(Payment original, IReadOnlyList<Payment> settlements, long reportedKopecks) =>
        Math.Max(0, original.RefundDueKopecks - AlreadyRefunded(original, settlements) - reportedKopecks);

    public static long AlreadyRefunded(Payment original, IEnumerable<Payment> settlements)
        => settlements
            .Where(p => p.RefundOfPaymentId == original.Id && p.Kind is SettlementKind.Refund && p.Status is PaymentStatus.Completed)
            .Sum(p => p.AmountKopecks);

    // Call AFTER the just-confirmed attempt has already transitioned to Completed and is included in
    // `settlements` (or after passing its amount via `justConfirmedKopecks` if it is not yet persisted).
    public static bool IsFullyRefunded(Payment original, IEnumerable<Payment> settlements)
        => AlreadyRefunded(original, settlements) >= original.RefundDueKopecks;
}
