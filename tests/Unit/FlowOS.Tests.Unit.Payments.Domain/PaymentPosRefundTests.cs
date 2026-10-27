using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #6425 — InitiatePosRefund is the Refund-kind sibling of InitiatePosCharge (PaymentPosChargeTests): a
// monobank Tap-to-Phone refund attempt is handed to the terminal app the same way a charge is, but raises
// PosRefundInitiated, not PosChargeInitiated, because money is moving OUT on this row. Settlement itself
// reuses MarkRefundConfirmed/MarkRefundRejected as-is (DEC-069-A) — those are already covered by
// PaymentRefundTests and are not re-tested here.
public sealed class PaymentPosRefundTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly PosOperationToken Token = new("mono-terminal-refund-id");

    private static Payment RefundAttempt()
    {
        var original = Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 85000,
            "Килимок для йоги", provider: PaymentProvider.MonobankTerminal);
        original.MarkCompleted("callback", Now);
        return Payment.CreateRefundAttempt(Tenant, original.OrderId, original, 85000,
            $"{original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "client asked", Now);
    }

    [Fact]
    public void InitiatePosRefund_FromPending_RecordsToken_StaysPending_EmitsPosRefundInitiated()
    {
        var attempt = RefundAttempt();
        attempt.InitiatePosRefund(Token, Now);

        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        Assert.Equal(Token, attempt.PosOperationToken);
        Assert.Single(attempt.DomainEvents.OfType<PosRefundInitiated>());
        Assert.Empty(attempt.DomainEvents.OfType<PosChargeInitiated>());
    }

    [Fact]
    public void InitiatePosRefund_Twice_Throws()
    {
        var attempt = RefundAttempt();
        attempt.InitiatePosRefund(Token, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => attempt.InitiatePosRefund(Token, Now));
        Assert.Equal("payment.pos_charge_already_initiated", ex.Message);
    }

    // A Charge-kind row must go through InitiatePosCharge — the two raise direction-distinct events, and
    // a feed/report reading PosRefundInitiated on money coming IN would misreport the direction.
    [Fact]
    public void InitiatePosRefund_OnAChargeRow_Throws()
    {
        var charge = Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 85000, "Mat");

        var ex = Assert.Throws<InvalidOperationException>(() => charge.InitiatePosRefund(Token, Now));
        Assert.Equal("payment.refund_pos_initiate_requires_refund_kind", ex.Message);
    }

    [Fact]
    public void InitiatePosRefund_ThenMarkRefundConfirmed_Settles()
    {
        var attempt = RefundAttempt();
        attempt.InitiatePosRefund(Token, Now);
        attempt.MarkRefundConfirmed(Now);

        Assert.Equal(PaymentStatus.Completed, attempt.Status);
        Assert.Single(attempt.DomainEvents.OfType<PaymentRefundConfirmed>());
    }
}
