// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// DEC-260 D23-O2 — what a refund actually does once the studio's chosen way meets the facts of this refund.
// A chosen way is honoured, or the refund goes the same way as the charge and FallbackReason says why. Never a
// silent switch: the caller can show the reason, and a refund is never refused only because of a preference.
public readonly record struct RefundWay(RefundDestination Way, string? FallbackReason)
{
    public const string CashNotAccepted = "payment.refund_way_cash_not_accepted";
    public const string CashCoversWholePaymentOnly = "payment.refund_way_cash_whole_payment_only";

    public bool IsFallback => FallbackReason is not null;

    // wholePayment — this refund returns the whole of the charge and nothing was refunded before. A cash refund
    // is recorded against the payment as one fact, so a part of it goes the way the charge came.
    public static RefundWay Resolve(RefundDestination chosen, bool cashAccepted, bool wholePayment) => chosen switch
    {
        RefundDestination.Cash when !cashAccepted => new(RefundDestination.SameWay, CashNotAccepted),
        RefundDestination.Cash when !wholePayment => new(RefundDestination.SameWay, CashCoversWholePaymentOnly),
        RefundDestination.Cash => new(RefundDestination.Cash, null),
        _ => new(RefundDestination.SameWay, null),
    };
}
