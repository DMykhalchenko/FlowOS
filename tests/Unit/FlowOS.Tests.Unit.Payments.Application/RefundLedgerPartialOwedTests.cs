// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// D52-X69a (#12188) — a charge owed back for the difference only is «fully refunded» once the difference has gone, not the whole charge.
public sealed class RefundLedgerPartialOwedTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private static (Payment Charge, Payment Attempt) ChargeAndConfirmedAttempt(long owed, long refunded)
    {
        var tenant = TenantId.New();
        var order = OrderId.New();
        var charge = Payment.Create(tenant, order, PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-a", 40_000, "class", provider: PaymentProvider.LiqPay);
        charge.MarkCompleted("{}", Now);
        charge.MarkRefundOwed(RefundOwedReason.TransferDifference, Now, owed);
        var attempt = Payment.CreateRefundAttempt(tenant, order, charge, refunded, "refund-1", RefundOwedReason.TransferDifference, Now);
        attempt.MarkRefundConfirmed(Now);
        return (charge, attempt);
    }

    [Fact]
    public void TheDifferenceReturned_IsFullyRefunded_WhileTheWholeChargeWouldNotBe()
    {
        var (charge, attempt) = ChargeAndConfirmedAttempt(owed: 15_000, refunded: 15_000);

        Assert.True(RefundLedger.IsFullyRefunded(charge, [charge, attempt]));
    }

    [Fact]
    public void LessThanTheDifferenceReturned_IsNotYetFullyRefunded()
    {
        var (charge, attempt) = ChargeAndConfirmedAttempt(owed: 15_000, refunded: 10_000);

        Assert.False(RefundLedger.IsFullyRefunded(charge, [charge, attempt]));
    }
}
