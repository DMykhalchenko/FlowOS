// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// #12828 — one charge the acquirer took for a subscription, and what of it went back. Money actually received is read from here:
// the subscription's own state says what Pro the subject holds, never what was paid for it.
public sealed class SubscriptionCharge
{
    public Guid Id { get; private set; }

    /// <summary>The provider order_id — one charge per order.</summary>
    public string OrderId { get; private set; } = null!;

    public BillingChargePurpose Purpose { get; private set; }

    /// <summary>The sum the acquirer named. Null when nothing it said carried one (an operator's word); never computed from a price list.</summary>
    public long? AmountKopecks { get; private set; }

    public DateTimeOffset RecordedAt { get; private set; }

    /// <summary>The sum returned so far. Null while <see cref="RefundedAt"/> is set means «refunded, sum unknown».</summary>
    public long? RefundedKopecks { get; private set; }

    public DateTimeOffset? RefundedAt { get; private set; }

    private SubscriptionCharge() { }

    internal SubscriptionCharge(string orderId, BillingChargePurpose purpose, long? amountKopecks, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        OrderId = orderId;
        Purpose = purpose;
        AmountKopecks = amountKopecks;
        RecordedAt = now;
    }

    internal void KnowAmount(long? amountKopecks) => AmountKopecks ??= amountKopecks;

    // The acquirer reports the total returned so far, so a later report can only raise it and a replay changes nothing.
    internal void Refund(long? returnedKopecks, DateTimeOffset now)
    {
        var returned = returnedKopecks ?? AmountKopecks;
        if (returned > (RefundedKopecks ?? 0))
            RefundedKopecks = returned;
        RefundedAt ??= now;
    }
}
