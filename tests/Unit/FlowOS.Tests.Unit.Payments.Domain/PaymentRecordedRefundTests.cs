using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #5883 — a refund the host already paid out of band: its own Refund row, born Completed, no provider.
public sealed class PaymentRecordedRefundTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly OrderId Order = OrderId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static Payment CompletedCharge()
    {
        var payment = Payment.Create(Tenant, Order, Client, $"order-{Guid.NewGuid():N}", 50000, "Test payment",
            provider: PaymentProvider.Monobank);
        payment.MarkCompleted("callback", Now);
        return payment;
    }

    [Fact]
    public void ARecordedRefund_IsACompletedRefundRow_AttestedByTheActor()
    {
        var charge = CompletedCharge();

        var refund = Payment.CreateRecordedRefund(Tenant, Order, charge, 20000, "refund-1", "returned_by_host", "actor-1", Now);

        Assert.Equal(SettlementKind.Refund, refund.Kind);
        Assert.Equal(PaymentStatus.Completed, refund.Status);
        Assert.Equal(charge.Id, refund.RefundOfPaymentId);
        Assert.Equal(RefundSource.ManualReconciliation, refund.RefundSourceKind);
        Assert.Equal("actor-1", refund.RefundActorId);
        Assert.Contains(refund.DomainEvents, e => e is PaymentRefundConfirmed);
    }

    [Fact]
    public void ARecordedRefund_SubtractsFromTheOrdersBalance()
    {
        var charge = CompletedCharge();
        var refund = Payment.CreateRecordedRefund(Tenant, Order, charge, 20000, "refund-1", "returned_by_host", "actor-1", Now);

        Assert.Equal(-20000, SettlementLine.From(refund).SettledKopecks);
    }

    [Fact]
    public void ARecordedRefund_DoesNotMutateTheChargeItReverses()
    {
        var charge = CompletedCharge();

        Payment.CreateRecordedRefund(Tenant, Order, charge, 20000, "refund-1", "returned_by_host", "actor-1", Now);

        Assert.Equal(PaymentStatus.Completed, charge.Status);
    }

    [Fact]
    public void ARecordedRefund_OfAPendingCharge_IsRefused()
    {
        var pending = Payment.Create(Tenant, Order, Client, "order-p", 50000, "Test", provider: PaymentProvider.Monobank);

        var ex = Assert.Throws<InvalidOperationException>(
            () => Payment.CreateRecordedRefund(Tenant, Order, pending, 100, "refund-1", "r", "a", Now));

        Assert.Equal("payment.refund_requires_completed", ex.Message);
    }

    [Fact]
    public void ARecordedRefund_OfAnotherRefund_IsRefused()
    {
        var charge = CompletedCharge();
        var refund = Payment.CreateRecordedRefund(Tenant, Order, charge, 100, "refund-1", "r", "a", Now);

        Assert.Throws<InvalidOperationException>(
            () => Payment.CreateRecordedRefund(Tenant, Order, refund, 100, "refund-2", "r", "a", Now));
    }

    [Fact]
    public void ARecordedRefund_OfNothing_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Payment.CreateRecordedRefund(Tenant, Order, CompletedCharge(), 0, "refund-1", "r", "a", Now));

        Assert.Equal("payment.amount_invalid", ex.Message);
    }
}
