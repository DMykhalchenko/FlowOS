using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #2872 — the PrivatBank «Термінал» (NFC POS) in-person charge on the Payment aggregate. It is realtime
// and BANK-CONFIRMED, so it models like the online path (Create → initiate/record token → mark
// completed/failed on the check.php result), NOT the manual Accept. Idempotent, terminal states sticky,
// and a token in flight is never money received (the order can't be fulfilled until completion).
public sealed class PaymentPosChargeTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly PosOperationToken Token = new("jwt-operation-token");

    private static Payment Pending() =>
        Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 85000, "Килимок для йоги");

    [Fact]
    public void InitiatePosCharge_FromPending_RecordsToken_StaysPending_EmitsInitiated()
    {
        var p = Pending();
        p.InitiatePosCharge(Token, Now);

        Assert.Equal(PaymentStatus.Pending, p.Status);
        Assert.Equal(Token, p.PosOperationToken);
        Assert.Single(p.DomainEvents.OfType<PosChargeInitiated>());
    }

    [Fact]
    public void InitiatePosCharge_Twice_Throws()
    {
        var p = Pending();
        p.InitiatePosCharge(Token, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => p.InitiatePosCharge(Token, Now));
        Assert.Equal("payment.pos_charge_already_initiated", ex.Message);
    }

    [Fact]
    public void MarkPosChargeCompleted_AfterInitiate_Settles_EmitsCompleted()
    {
        var p = Pending();
        p.InitiatePosCharge(Token, Now);
        p.MarkPosChargeCompleted("bank-ref-123", Now);

        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Equal("bank-ref-123", p.CallbackData);
        Assert.NotNull(p.CompletedAt);
        Assert.Single(p.DomainEvents.OfType<PosChargeCompleted>());
    }

    [Fact]
    public void MarkPosChargeCompleted_WithoutInitiate_Throws()
    {
        var p = Pending();

        var ex = Assert.Throws<InvalidOperationException>(() => p.MarkPosChargeCompleted("bank-ref", Now));
        Assert.Equal("payment.pos_charge_not_initiated", ex.Message);
    }

    [Fact]
    public void MarkPosChargeCompleted_IsIdempotent_OnRepeat()
    {
        var p = Pending();
        p.InitiatePosCharge(Token, Now);
        p.MarkPosChargeCompleted("bank-ref-1", Now);
        p.MarkPosChargeCompleted("bank-ref-2", Now); // repeated check.php poll — no-op

        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Equal("bank-ref-1", p.CallbackData);
        Assert.Single(p.DomainEvents.OfType<PosChargeCompleted>());
    }

    [Fact]
    public void MarkPosChargeFailed_AfterInitiate_Fails_EmitsFailed()
    {
        var p = Pending();
        p.InitiatePosCharge(Token, Now);
        p.MarkPosChargeFailed("terminal.declined", Now);

        Assert.Equal(PaymentStatus.Failed, p.Status);
        Assert.Equal("terminal.declined", p.FailureCode);
        Assert.Single(p.DomainEvents.OfType<PosChargeFailed>());
    }

    [Fact]
    public void TerminalState_IsSticky_LateCompletedAfterFailed_DoesNotFlip()
    {
        var p = Pending();
        p.InitiatePosCharge(Token, Now);
        p.MarkPosChargeFailed("terminal.declined", Now);
        p.MarkPosChargeCompleted("bank-ref", Now); // a late/duplicate result never revives a settled charge

        Assert.Equal(PaymentStatus.Failed, p.Status);
    }

    // #10905 (audit H5) — the sticky Failed state above stays: a late completion never flips the row to Completed, but the bank's money is real and says so.
    [Fact]
    public void MarkPosChargeCompletedAfterFailure_AfterTheGraceLapse_MovesToRefundOwed_EmitsRefundOwed()
    {
        var p = Pending();
        p.InitiatePosCharge(Token, Now);
        p.MarkPosChargeFailed("terminal.declined", Now);
        p.LapseAfterFailure(Now);

        p.MarkPosChargeCompletedAfterFailure("bank-ref", Now);

        Assert.Equal(PaymentStatus.RefundOwed, p.Status);
        Assert.Equal(RefundOwedReason.LateSettlementAfterFailure, p.RefundReason);
        Assert.Equal("bank-ref", p.CallbackData);
        var raised = Assert.Single(p.DomainEvents.OfType<PaymentRefundOwed>());
        Assert.Equal(RefundOwedReason.LateSettlementAfterFailure, raised.Reason);
    }

    // #11263 — inside the grace window nothing the refusal implied has been undone, so the bank's success completes the charge as the monobank and LiqPay mirrors do (#10908).
    [Fact]
    public void MarkPosChargeCompletedAfterFailure_InsideTheGrace_CompletesThroughTheOrdinaryPath()
    {
        var p = Pending();
        p.InitiatePosCharge(Token, Now);
        p.MarkPosChargeFailed("terminal.declined", Now);

        p.MarkPosChargeCompletedAfterFailure("bank-ref", Now);

        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Equal("bank-ref", p.CallbackData);
        Assert.Single(p.DomainEvents.OfType<PosChargeCompleted>());
        Assert.Empty(p.DomainEvents.OfType<PaymentRefundOwed>());
        p.MarkPosChargeCompletedAfterFailure("bank-ref", Now);
        Assert.Single(p.DomainEvents.OfType<PosChargeCompleted>());
    }

    [Fact]
    public void MarkPosChargeCompletedAfterFailure_FromPendingOrRepeated_IsANoOp()
    {
        var pending = Pending();
        pending.InitiatePosCharge(Token, Now);
        pending.MarkPosChargeCompletedAfterFailure("bank-ref", Now);
        Assert.Equal(PaymentStatus.Pending, pending.Status);

        var failed = Pending();
        failed.InitiatePosCharge(Token, Now);
        failed.MarkPosChargeFailed("terminal.declined", Now);
        failed.LapseAfterFailure(Now);
        failed.MarkPosChargeCompletedAfterFailure("bank-ref", Now);
        failed.MarkPosChargeCompletedAfterFailure("bank-ref", Now);

        Assert.Single(failed.DomainEvents.OfType<PaymentRefundOwed>());
    }
}
