// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

// One settlement row's contribution to its order's balance — the shape the aggregate needs, without a
// reference to the Payment aggregate that produced it.
public readonly record struct SettlementLine(
    SettlementKind Kind,
    long AmountKopecks,
    PaymentStatus Status,
    PaymentId? Id = null,
    PaymentId? RefundOfPaymentId = null)
{
    public static SettlementLine From(Payment payment)
        => new(payment.Kind, payment.AmountKopecks, payment.Status, payment.Id, payment.RefundOfPaymentId);

    // Money — or a waiver — that has actually landed. Pending/Failed/Expired settle nothing: an attempt
    // in flight is not a payment, and expiry is a presumption about an abandoned checkout rather than a
    // statement about the money (#3417). Refunded is a row whose money came back, so it nets to zero.
    //
    // CreditOwed never contributes, whatever its status: it documents an obligation on money that never
    // moved (#3447), so it must not itself change the balance the way an actual Refund does.
    public long SettledKopecks => Kind is SettlementKind.CreditOwed ? 0 : Status switch
    {
        PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.RefundOwed => Signed,
        _ => 0,
    };

    // A refund row subtracts; every other kind adds. RefundOwed on a charge row still counts as received:
    // the studio is holding the money and owes it back, which is an obligation, not a reversal (DEC-069).
    private long Signed => Kind is SettlementKind.Refund ? -AmountKopecks : AmountKopecks;
}
