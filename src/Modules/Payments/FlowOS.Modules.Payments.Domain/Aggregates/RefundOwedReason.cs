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

    // #6088 — the shop-order twin of BookingCancelled, kept as its own value rather than reused: a
    // reader of a payment's refund reason must be able to tell WHICH obligation the client cancelled
    // without cross-referencing the order's subject-ref prefix. Written only by
    // PaymentRefundOwedOnShopOrderCancellationHandler.
    public const string ShopOrderCancelled = "shop_order.cancelled";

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

    // #5890 — not an OWED reason (nothing is owed: the money already left). It is the RefundReason a row
    // carries when the provider reported the reversal itself; kept out of `All`, which gates MarkRefundOwed.
    public const string ReversedByProvider = "payment.reversed_by_provider";

    // #5889 — the provider's callback reported a different amount than the payment row was minted for.
    // Which side is right is not decidable here, so the row is settled as the provider says it is and
    // flagged for the host rather than left looking like a clean completion.
    public const string AmountMismatch = "payment.amount_mismatch";

    // #8657 — money settled against a membership purchase that was already cancelled while its order still
    // stands. Not SettledAfterOrderVoided: the order was never voided, and the host reads this text next to a
    // live order. Written only by PaymentRefundOwedOnSettlementOfCancelledMembershipPurchaseHandler.
    public const string SettledAfterPurchaseCancelled = "payment.settled_after_purchase_cancelled";

    // #7486 layer 8d — a client merge left one booking paid twice and the host chose «Повернути одну»: the payment settled LATER is the one owed back. Written only by
    // MarkMergeDuplicateRefundOwedHandler; the row of «Потребує дії» it opens says «з дубля · після об'єднання».
    public const string MergeDuplicate = "payment.merge_duplicate";

    // D52-X39d (#11551) — a gift membership nobody activated passed its date: the prepayment goes back to the buyer. Written only by PaymentRefundOwedOnMembershipGiftExpiredHandler.
    public const string GiftNotActivated = "payment.gift_not_activated";

    // D52-X69a (#12188) — a class moved to a cheaper one: the difference goes back the way it was paid. The row carries the amount owed (RefundOwedKopecks), not the whole charge.
    public const string TransferDifference = "payment.transfer_difference";

    // #12365 — the host accepted a checkout by hand while its online page was still open, and the page was then paid too: the online money is owed back. Written only by Payment.SplitOffHandReceipt.
    public const string PaidTwice = "payment.paid_twice";

    public static readonly IReadOnlyCollection<string> All =
        [BookingCancelled, ShopOrderCancelled, SettledAfterOrderVoided, LateSettlementAfterFailure, AmountMismatch, SettledAfterPurchaseCancelled, MergeDuplicate, GiftNotActivated, TransferDifference, PaidTwice];
}
