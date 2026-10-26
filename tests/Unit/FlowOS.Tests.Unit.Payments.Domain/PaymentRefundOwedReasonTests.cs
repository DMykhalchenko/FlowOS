using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #3824 — the reason a settled row is owed back is a CLOSED set (RefundOwedReason.All), enforced where every
// call site passes through.
public sealed class PaymentRefundOwedReasonTests
{
    private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    private static Payment Completed()
    {
        var payment = Payment.Create(
            TenantId.New(), OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()),
            $"order-{Guid.NewGuid():N}", 50000, "Test payment", provider: PaymentProvider.Monobank);
        payment.MarkCompleted("callback", Now);
        return payment;
    }

    [Fact]
    public void AnUnrecognisedReason_IsRefused_AndLeavesTheRowSettled()
    {
        var payment = Completed();

        var error = Assert.Throws<InvalidOperationException>(() => payment.MarkRefundOwed("client_changed_mind", Now));

        Assert.Equal("payment.refund_owed_reason_not_recognised", error.Message);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Null(payment.RefundOwedAt);
    }

    [Fact]
    public void EveryRecognisedReason_IsAccepted()
    {
        Assert.All(RefundOwedReason.All, reason =>
        {
            var payment = Completed();

            payment.MarkRefundOwed(reason, Now);

            Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
            Assert.Equal(reason, payment.RefundReason);
        });
    }

    // The idempotent early return comes BEFORE the closed-set check, so an at-least-once replay of an
    // already-owed row is a no-op whatever reason a stale caller passes.
    [Fact]
    public void AReplayOnAnAlreadyOwedRow_IsANoOp_EvenWithAnUnrecognisedReason()
    {
        var payment = Completed();
        payment.MarkRefundOwed(RefundOwedReason.BookingCancelled, Now);

        payment.MarkRefundOwed("something_else_entirely", Now.AddHours(1));

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        Assert.Equal(RefundOwedReason.BookingCancelled, payment.RefundReason);
        Assert.Equal(Now, payment.RefundOwedAt);
    }
}
