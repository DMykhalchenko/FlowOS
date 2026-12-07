// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// D52-X69a (#12188) — a charge can be owed back for LESS than its amount (a class moved to a cheaper one returns the difference); «fully refunded» then means that amount.
public sealed class PaymentRefundOwedPartialTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private static Payment SettledCharge()
    {
        var charge = Payment.Create(TenantId.New(), OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-a", 40_000, "class");
        charge.MarkCompleted("{}", Now);
        return charge;
    }

    [Fact]
    public void ARowOwedForTheDifference_CarriesIt_AndTheWholeChargeOtherwise()
    {
        var partial = SettledCharge();
        partial.MarkRefundOwed(RefundOwedReason.TransferDifference, Now, 15_000);
        var whole = SettledCharge();
        whole.MarkRefundOwed(RefundOwedReason.BookingCancelled, Now);

        Assert.Equal(15_000, partial.RefundDueKopecks);
        Assert.Equal(40_000, whole.RefundDueKopecks);
        Assert.Null(whole.RefundOwedKopecks);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(40_001)]
    public void AnAmountOutsideTheCharge_IsRefused(long owed)
    {
        var charge = SettledCharge();

        Assert.Equal("payment.refund_owed_amount_invalid", Assert.Throws<InvalidOperationException>(() => charge.MarkRefundOwed(RefundOwedReason.TransferDifference, Now, owed)).Message);
    }

    // #12298 — the difference has gone back: the charge stays paid for the class, nothing is owed on it any more.
    [Fact]
    public void ReturningTheDifference_LeavesTheChargePaid_NotRefunded()
    {
        var charge = SettledCharge();
        charge.MarkRefundOwed(RefundOwedReason.TransferDifference, Now, 15_000);

        charge.MarkRefunded(RefundOwedReason.TransferDifference, Now);

        Assert.Equal(PaymentStatus.Completed, charge.Status);
        Assert.Null(charge.RefundOwedKopecks);
        Assert.Null(charge.RefundOwedAt);
        Assert.Null(charge.RefundedAt);
    }

    // #12298 — the whole charge becomes owed (the booking is cancelled) while the difference has not gone back yet.
    [Fact]
    public void OwingTheWholeOfAChargeOwedInPart_WidensIt()
    {
        var charge = SettledCharge();
        charge.MarkRefundOwed(RefundOwedReason.TransferDifference, Now, 15_000);

        charge.MarkRefundOwed(RefundOwedReason.BookingCancelled, Now);

        Assert.Equal(40_000, charge.RefundDueKopecks);
        Assert.Equal(RefundOwedReason.BookingCancelled, charge.RefundReason);
    }

    // #12298 — only the cancellation widens the debt: a late duplicate, void or amount report on the same row stays the no-op it was.
    [Theory]
    [InlineData(RefundOwedReason.MergeDuplicate)]
    [InlineData(RefundOwedReason.SettledAfterOrderVoided)]
    [InlineData(RefundOwedReason.AmountMismatch)]
    public void AnotherReasonWithoutAnAmount_LeavesTheDifferenceOwedAsItWas(string reason)
    {
        var charge = SettledCharge();
        charge.MarkRefundOwed(RefundOwedReason.TransferDifference, Now, 15_000);

        charge.MarkRefundOwed(reason, Now);

        Assert.Equal(15_000, charge.RefundDueKopecks);
        Assert.Equal(RefundOwedReason.TransferDifference, charge.RefundReason);
    }
}
