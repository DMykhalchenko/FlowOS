// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.Aggregates;

// #3824 — Payment.RefundReason was a free string, and five MarkRefundOwed call sites had drifted onto
// five different values, four of which named the SAME fact (money settled against an order that can no
// longer be honoured) under different spellings depending on which writer won the race:
// payment.order_voided (#3699), payment.completed_against_voided_order (ProcessLiqPayCallbackCommand),
// payment.settled_after_order_voided (#3821), membership_purchase.cancelled_after_settlement (#3821).
// The distinction a reader actually needs is not which of those four writers ran — it's whether the
// money is owed back because the CLIENT cancelled, or because it arrived too late to be honoured. That
// is two values, not five. Persisted as a string (RefundReason's column type), so this carries none of
// an ordinal enum's append-only constraint — renaming a value here is a data migration, not a decision
// about column layout.
public static class RefundOwedReason
{
    // The client (or host, on the client's behalf) cancelled the thing this payment funded, while the
    // payment was still settled. Written only by PaymentRefundOwedOnBookingCancellationHandler.
    public const string BookingCancelled = "booking.cancelled";

    // Money settled against an order that turned out to be void — whether the void was already recorded
    // when the settlement was discovered, or the settlement was discovered against an order already
    // void, or the void itself was refused because the settlement was already there. The order is not
    // being honoured; the client never cancelled anything.
    public const string SettledAfterOrderVoided = "payment.settled_after_order_voided";

    // #5060 — a Monobank callback proved the charge succeeded AFTER the payment had already been marked
    // Failed and its consumers (seat release, membership-purchase cancellation) had already acted. The
    // money is real; the seat/membership slot may already be gone, so the fix is compensating the money
    // back, never reversing the Failed status. Written by Payment.MarkCompletedByMonobankAfterFailure and,
    // since #5886, its LiqPay mirror MarkCompletedByLiqPayAfterFailure — same fact, either rail.
    public const string LateSettlementAfterFailure = "payment.late_settlement_after_failure";

    public static readonly IReadOnlyCollection<string> All =
        [BookingCancelled, SettledAfterOrderVoided, LateSettlementAfterFailure];
}
