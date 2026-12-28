// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// DEC-446 (#8702) — a refund cannot exceed what the provider said it took.
public sealed class PaymentReportedAmountTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly OrderId Order = OrderId.New();
    private static readonly DateTimeOffset Now = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static Payment Settled(long? reportedKopecks)
    {
        var payment = Payment.Create(Tenant, Order, Client, $"order-{Guid.NewGuid():N}", 35000, "Test payment",
            provider: PaymentProvider.LiqPay);
        payment.MarkCompleted("callback", Now);
        payment.RecordReportedAmount(reportedKopecks);
        return payment;
    }

    [Theory]
    [InlineData(null, 35000)]
    [InlineData(0L, 35000)]
    [InlineData(-100L, 35000)]
    [InlineData(10000L, 10000)]
    [InlineData(35000L, 35000)]
    [InlineData(50000L, 35000)]
    public void ReceivedKopecks_IsTheSmallerOfTheChargeAndAPositiveReport(long? reported, long received)
    {
        var payment = Settled(reported);

        Assert.Equal(received, payment.ReceivedKopecks);
        Assert.Equal(received, payment.RefundDueKopecks);
    }

    [Fact]
    public void RecordReportedAmount_KeepsTheFirstFigure()
    {
        var payment = Settled(10000);

        payment.RecordReportedAmount(35000);

        Assert.Equal(10000, payment.ReportedAmountKopecks);
    }

    [Fact]
    public void RefundAttempt_AboveWhatWasReceived_IsRefused()
    {
        var payment = Settled(10000);

        var ex = Assert.Throws<InvalidOperationException>(
            () => Payment.CreateRefundAttempt(Tenant, Order, payment, 10001, "refund-1", "host_settled", Now));

        Assert.Equal("payment.refund_amount_invalid", ex.Message);
        Assert.Equal(10000, Payment.CreateRefundAttempt(Tenant, Order, payment, 10000, "refund-2", "host_settled", Now).AmountKopecks);
    }

    [Fact]
    public void RecordedRefund_AboveWhatWasReceived_IsRefused()
    {
        var payment = Settled(10000);

        var ex = Assert.Throws<InvalidOperationException>(
            () => Payment.CreateRecordedRefund(Tenant, Order, payment, 10001, "refund-1", "overpaid", "host", Now));

        Assert.Equal("payment.refund_amount_invalid", ex.Message);
    }

    // Without ReceivedKopecks the row would read as «owed in part», and returning everything received would leave it Completed with money never taken.
    [Fact]
    public void ShortReceivedRow_ReturnedInFull_IsRefunded()
    {
        var payment = Settled(10000);
        payment.MarkRefundOwed(RefundOwedReason.AmountMismatch, Now);

        Assert.False(payment.IsOwedInPart);
        Assert.False(payment.IsPartialProviderReturn(10000));

        payment.MarkRefunded(RefundOwedReason.AmountMismatch, Now);

        Assert.Equal(PaymentStatus.Refunded, payment.Status);
    }
}
