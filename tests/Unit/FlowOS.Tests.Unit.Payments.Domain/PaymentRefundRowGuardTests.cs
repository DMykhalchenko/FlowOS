// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #8692 (AUD-PAYM-001/002) — a Refund-kind row sends money OUT, so it takes only the refund lifecycle
// (MarkRefundConfirmed, MarkRefundRejected, InitiatePosRefund), the way Accept already refuses it (#5084),
// and no factory mints one larger than the charge it reverses or against a charge that never settled.
public sealed class PaymentRefundRowGuardTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly OrderId Order = OrderId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    private static Payment CompletedCharge(long amount = 50000, PaymentProvider provider = PaymentProvider.LiqPay)
    {
        var charge = Payment.Create(Tenant, Order, Client, $"order-{Guid.NewGuid():N}", amount, "Test payment", provider: provider);
        charge.MarkCompleted("callback", Now);
        return charge;
    }

    private static Payment RefundAttempt()
    {
        var charge = CompletedCharge();
        charge.MarkRefundOwed(RefundOwedReason.BookingCancelled, Now);
        return Payment.CreateRefundAttempt(Tenant, Order, charge, 50000, $"{charge.ProviderOrderRef}:refund:a", "host_settled", Now);
    }

    private static void AssertRefused(Payment attempt, Action transition)
    {
        var ex = Assert.Throws<InvalidOperationException>(transition);
        Assert.Equal("payment.invalid_transition", ex.Message);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        Assert.Empty(attempt.DomainEvents.OfType<PaymentCompleted>());
        Assert.Empty(attempt.DomainEvents.OfType<PaymentFailed>());
        Assert.Empty(attempt.DomainEvents.OfType<MonobankPaymentCompleted>());
        Assert.Empty(attempt.DomainEvents.OfType<MonobankPaymentFailed>());
        Assert.Empty(attempt.DomainEvents.OfType<PosChargeCompleted>());
        Assert.Empty(attempt.DomainEvents.OfType<PosChargeFailed>());
    }

    // A Refund row can no longer be given an invoice (#9077), so the way to reach the check that matters in the Monobank transitions — the row's KIND, not the
    // missing invoice — is to set the invoice below the guard. Without it, removing RequireChargeKind would still be refused, by the missing-invoice check with the same key.
    private static void GiveInvoiceBelowTheGuard(Payment payment) =>
        typeof(Payment).GetProperty(nameof(Payment.MonobankInvoiceId))!.SetValue(payment, new MonobankInvoiceId("inv_refund_row"));

    [Fact]
    public void MarkCompletedByMonobank_OnARefundAttempt_IsRefused()
    {
        var attempt = RefundAttempt();
        GiveInvoiceBelowTheGuard(attempt);

        AssertRefused(attempt, () => attempt.MarkCompletedByMonobank("callback", Now));
    }

    [Fact]
    public void MarkFailedByMonobank_OnARefundAttempt_IsRefused()
    {
        var attempt = RefundAttempt();
        GiveInvoiceBelowTheGuard(attempt);

        AssertRefused(attempt, () => attempt.MarkFailedByMonobank("failure", "callback", Now));
    }

    [Fact]
    public void AttachMonobankInvoice_OnARefundAttempt_IsRefusedWithInvoiceAttachRequiresChargeKind()
    {
        var attempt = RefundAttempt();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            attempt.AttachMonobankInvoice(new MonobankInvoiceId("inv_refund_row"), "https://pay.monobank.ua/inv_refund_row", Now));

        Assert.Equal("payment.invoice_attach_requires_charge_kind", ex.Message);
        Assert.Null(attempt.MonobankInvoiceId);
        Assert.Empty(attempt.DomainEvents.OfType<MonobankInvoiceCreated>());
    }

    [Fact]
    public void MarkCompleted_OnARefundAttempt_IsRefused_BecauseItWouldAnnounceMoneyReceived()
    {
        var attempt = RefundAttempt();

        AssertRefused(attempt, () => attempt.MarkCompleted("callback", Now));
    }

    [Fact]
    public void MarkFailed_OnARefundAttempt_IsRefused_BecauseItIsNotARefusedCharge()
    {
        var attempt = RefundAttempt();

        AssertRefused(attempt, () => attempt.MarkFailed("declined", "callback", Now));
    }

    [Fact]
    public void MarkPosChargeCompleted_OnAPosRefundAttempt_IsRefused_BecauseItWouldRaiseAChargeEvent()
    {
        var attempt = RefundAttempt();
        attempt.InitiatePosRefund(new PosOperationToken(Guid.NewGuid().ToString("D")), Now);

        AssertRefused(attempt, () => attempt.MarkPosChargeCompleted("rrn-1", Now));
    }

    [Fact]
    public void MarkPosChargeFailed_OnAPosRefundAttempt_IsRefused()
    {
        var attempt = RefundAttempt();
        attempt.InitiatePosRefund(new PosOperationToken(Guid.NewGuid().ToString("D")), Now);

        AssertRefused(attempt, () => attempt.MarkPosChargeFailed("declined", Now));
    }

    [Fact]
    public void InitiatePosCharge_OnARefundAttempt_IsRefused_BecauseTheRefundHandoffIsInitiatePosRefund()
    {
        var attempt = RefundAttempt();

        AssertRefused(attempt, () => attempt.InitiatePosCharge(new PosOperationToken("t"), Now));
    }

    [Fact]
    public void MonobankSettlement_OnARefundAttempt_IsRefused()
    {
        var attempt = RefundAttempt();
        GiveInvoiceBelowTheGuard(attempt);

        AssertRefused(attempt, () => attempt.MarkCompletedByMonobank("callback", Now));
        AssertRefused(attempt, () => attempt.MarkFailedByMonobank("declined", "callback", Now));
    }

    [Fact]
    public void TheRefundLifecycle_StillWorksOnARefundAttempt()
    {
        var confirmed = RefundAttempt();
        confirmed.MarkRefundConfirmed(Now);
        Assert.Equal(PaymentStatus.Completed, confirmed.Status);
        Assert.Single(confirmed.DomainEvents.OfType<PaymentRefundConfirmed>());

        var rejected = RefundAttempt();
        rejected.MarkRefundRejected("declined", Now);
        Assert.Equal(PaymentStatus.RefundFailed, rejected.Status);

        var pos = RefundAttempt();
        pos.InitiatePosRefund(new PosOperationToken("t"), Now);
        Assert.Single(pos.DomainEvents.OfType<PosRefundInitiated>());
    }

    [Fact]
    public void CreateRefundAttempt_LargerThanTheChargeItReverses_IsRefused()
    {
        var charge = CompletedCharge(amount: 50000);
        charge.MarkRefundOwed(RefundOwedReason.BookingCancelled, Now);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            Payment.CreateRefundAttempt(Tenant, Order, charge, 50001, "ref:refund:a", "host_settled", Now));
        Assert.Equal("payment.refund_amount_invalid", ex.Message);
    }

    [Fact]
    public void CreateRefundAttempt_OfExactlyTheChargeAmount_IsAllowed()
    {
        var charge = CompletedCharge(amount: 50000);
        charge.MarkRefundOwed(RefundOwedReason.BookingCancelled, Now);

        var attempt = Payment.CreateRefundAttempt(Tenant, Order, charge, 50000, "ref:refund:a", "host_settled", Now);

        Assert.Equal(50000, attempt.AmountKopecks);
    }

    [Fact]
    public void CreateRefundAttempt_AgainstAChargeThatNeverSettled_IsRefused()
    {
        var pending = Payment.Create(Tenant, Order, Client, $"order-{Guid.NewGuid():N}", 50000, "Test payment",
            provider: PaymentProvider.LiqPay);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            Payment.CreateRefundAttempt(Tenant, Order, pending, 50000, "ref:refund:a", "host_settled", Now));
        Assert.Equal("payment.refund_requires_completed", ex.Message);
    }

    [Fact]
    public void CreateRefundAttempt_AgainstAnotherRefundRow_IsRefused()
    {
        var first = RefundAttempt();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            Payment.CreateRefundAttempt(Tenant, Order, first, 100, "ref:refund:b", "host_settled", Now));
        Assert.Equal("payment.refund_requires_completed", ex.Message);
    }

    [Fact]
    public void CreateRecordedRefund_LargerThanTheChargeItReverses_IsRefused()
    {
        var charge = CompletedCharge(amount: 50000);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            Payment.CreateRecordedRefund(Tenant, Order, charge, 50001, "ref:refund:a", "returned_by_host", "actor-1", Now));
        Assert.Equal("payment.refund_amount_invalid", ex.Message);
    }
}
