// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #9068 (AUD-PAYM-023/025) — the guards of the money path that no Domain test named: what an order may be charged
// (EnsureChargeable, INV-PAY-031), what a CreditOwed row contributes (INV-PAY-017), the edge of "refund ≤ paid"
// (INV-PAY-028/029), the manual refund and the two refund keys (INV-PAY-001). Fixed instants, exact keys.
public sealed class PaymentMoneyGuardTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private static Order OrderOwing(long amount) =>
        Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, $"subject-{Guid.NewGuid():N}", amount, "Хатха-йога", Now);

    private static SettlementLine Settled(long amount) => new(SettlementKind.Charge, amount, PaymentStatus.Completed);

    private static Payment Pending(long amount = 50000) =>
        Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", amount, "Test payment");

    private static Payment CompletedCharge(long amount = 50000)
    {
        var charge = Pending(amount);
        charge.MarkCompleted("callback", Now);
        return charge;
    }

    [Fact]
    public void EnsureChargeable_OnAnOrderAlreadySettled_RefusesWithOrderAlreadySettled()
    {
        var order = OrderOwing(10000);

        var ex = Assert.Throws<InvalidOperationException>(() => order.EnsureChargeable(1, [Settled(10000)]));

        Assert.Equal("payment.order_already_settled", ex.Message);
    }

    [Fact]
    public void EnsureChargeable_AboveWhatIsOutstanding_RefusesWithAmountExceedsOutstanding()
    {
        var order = OrderOwing(10000);

        var ex = Assert.Throws<InvalidOperationException>(() => order.EnsureChargeable(6001, [Settled(4000)]));

        Assert.Equal("payment.amount_exceeds_outstanding", ex.Message);
    }

    [Fact]
    public void EnsureChargeable_ForExactlyWhatIsOutstanding_Passes()
    {
        var order = OrderOwing(10000);

        order.EnsureChargeable(6000, [Settled(4000)]);
    }

    [Fact]
    public void SettlementLine_OfCreditOwed_NeverContributesToTheBalance()
    {
        var credit = new SettlementLine(SettlementKind.CreditOwed, 5000, PaymentStatus.Completed);

        Assert.Equal(0, credit.SettledKopecks);
        Assert.Equal(10000, OrderOwing(10000).OutstandingKopecks([credit]));
    }

    [Fact]
    public void CreateRecordedRefund_OfExactlyTheChargesAmount_IsAllowed()
    {
        var charge = CompletedCharge(50000);

        var refund = Payment.CreateRecordedRefund(Tenant, OrderId.New(), charge, 50000, $"{charge.ProviderOrderRef}:refund:a", "host_settled", "host-1", Now);

        Assert.Equal(50000, refund.AmountKopecks);
        Assert.Equal(SettlementKind.Refund, refund.Kind);
    }

    [Fact]
    public void CreateRecordedRefund_OneKopeckAboveTheCharge_IsRefused()
    {
        var charge = CompletedCharge(50000);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            Payment.CreateRecordedRefund(Tenant, OrderId.New(), charge, 50001, $"{charge.ProviderOrderRef}:refund:a", "host_settled", "host-1", Now));

        Assert.Equal("payment.refund_amount_invalid", ex.Message);
    }

    [Fact]
    public void MarkRefundedManually_OnACompletedCharge_RefundsItAndRaisesTheManualEvent()
    {
        var charge = CompletedCharge();
        charge.ClearDomainEvents();

        charge.MarkRefundedManually("клієнт повернув кошти на касі", "host-1", "bank-ref-77", Now);

        Assert.Equal(PaymentStatus.Refunded, charge.Status);
        Assert.Equal(RefundSource.ManualReconciliation, charge.RefundSourceKind);
        Assert.Equal("host-1", charge.RefundActorId);
        Assert.Equal("bank-ref-77", charge.RefundProviderTransactionReference);
        var raised = Assert.Single(charge.DomainEvents.OfType<PaymentRefundedManually>());
        Assert.Equal("bank-ref-77", raised.ProviderTransactionReference);
    }

    [Fact]
    public void MarkRefundedManually_OnAPaymentThatNeverSettled_IsRefusedWithRefundRequiresCompleted()
    {
        var pending = Pending();

        var ex = Assert.Throws<InvalidOperationException>(() => pending.MarkRefundedManually("reason", "host-1", "bank-ref-77", Now));

        Assert.Equal("payment.refund_requires_completed", ex.Message);
        Assert.Equal(PaymentStatus.Pending, pending.Status);
        Assert.Empty(pending.DomainEvents.OfType<PaymentRefundedManually>());
    }

    [Fact]
    public void MarkRefunded_OnAPaymentThatNeverSettled_IsRefusedWithRefundRequiresCompleted()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Pending().MarkRefunded("reason", Now));

        Assert.Equal("payment.refund_requires_completed", ex.Message);
    }

    [Fact]
    public void MarkRefundOwed_OnAPaymentThatNeverSettled_IsRefusedWithRefundOwedRequiresCompleted()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Pending().MarkRefundOwed(RefundOwedReason.BookingCancelled, Now));

        Assert.Equal("payment.refund_owed_requires_completed", ex.Message);
    }
}
