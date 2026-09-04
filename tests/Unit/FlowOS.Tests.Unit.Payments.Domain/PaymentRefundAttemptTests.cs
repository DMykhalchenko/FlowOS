using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// DEC-069-A (#3419) — a provider refund attempt is its own SettlementKind.Refund row against the same
// order, never a mutation of the charge row it reverses (ruling #1: that row stays RefundOwed).
public sealed class PaymentRefundAttemptTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly OrderId Order = OrderId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static Payment RefundOwedCharge()
    {
        var payment = Payment.Create(Tenant, Order, Client, $"order-{Guid.NewGuid():N}", 10000, "Test payment",
            provider: PaymentProvider.LiqPay);
        payment.MarkCompleted("callback", Now);
        payment.MarkRefundOwed("booking.cancelled", Now);
        return payment;
    }

    // #5084 — a refund attempt is Pending by construction (it is saved before the provider call), and
    // Accept gated on IsSettleable alone, which Pending satisfies. So a host could accept a refund: the
    // ledger would record money RECEIVED on the row that exists to send money OUT, and the order's
    // outstanding arithmetic would read it as an inbound settlement.
    [Fact]
    public void Accept_OnARefundAttempt_IsRefused()
    {
        var attempt = Payment.CreateRefundAttempt(Tenant, Order, RefundOwedCharge(), 10000, "refund-1", "host_settled", Now);

        Assert.Equal(PaymentStatus.Pending, attempt.Status);

        var ex = Assert.Throws<InvalidOperationException>(() => attempt.Accept("cash", Now));

        Assert.Equal("payment.refund_not_acceptable", ex.Message);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        Assert.Null(attempt.AcceptedAt);
        Assert.Empty(attempt.DomainEvents.OfType<PaymentAccepted>());
    }

    // The control, and it is what stops the guard above from being "Accept never works". Every kind that
    // legitimately reaches Accept does so from its own creating command — Cash from RecordOfflinePayment,
    // Comp from RecordComp, CreditOwed from RepointOrderSubject — so refusing one of THOSE would break a
    // real flow. WriteOff has no creating command today, so it reaches Accept from nowhere — it is in the
    // theory anyway, because the claim is about the ENUM, and an enumeration that skips the one value
    // nobody constructs is the same shortcut this bug's sibling (#5081/#5082) was filed for. All six
    // kinds are now either refused by name or covered here.
    [Theory]
    [InlineData(SettlementKind.Charge)]
    [InlineData(SettlementKind.Cash)]
    [InlineData(SettlementKind.Comp)]
    [InlineData(SettlementKind.WriteOff)]
    [InlineData(SettlementKind.CreditOwed)]
    public void Accept_OnEveryOtherKind_StillWorks(SettlementKind kind)
    {
        var payment = Payment.Create(Tenant, Order, Client, $"order-{Guid.NewGuid():N}", 10000, "Test payment", kind);

        payment.Accept("cash", Now);

        Assert.Equal(PaymentStatus.Accepted, payment.Status);
        Assert.Single(payment.DomainEvents.OfType<PaymentAccepted>());
    }

    [Fact]
    public void CreateRefundAttempt_FromChargeWithProvider_CarriesProviderAndBackReference()
    {
        var original = RefundOwedCharge();

        var attempt = Payment.CreateRefundAttempt(Tenant, Order, original, 10000, "refund-1", "host_settled", Now);

        Assert.Equal(SettlementKind.Refund, attempt.Kind);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        Assert.Equal(PaymentProvider.LiqPay, attempt.Provider);
        Assert.Equal(original.Id, attempt.RefundOfPaymentId);
    }

    [Fact]
    public void CreateRefundAttempt_ZeroOrNegativeAmount_Throws()
    {
        var original = RefundOwedCharge();

        var error = Assert.Throws<InvalidOperationException>(
            () => Payment.CreateRefundAttempt(Tenant, Order, original, 0, "refund-1", "host_settled", Now));
        Assert.Equal("payment.amount_invalid", error.Message);
    }

    [Fact]
    public void CreateRefundAttempt_OriginalHasNoProvider_Throws()
    {
        var original = Payment.Create(Tenant, Order, Client, $"order-{Guid.NewGuid():N}", 10000, "Test payment",
            SettlementKind.Cash);
        original.Accept("cash", Now);
        original.MarkRefundOwed("booking.cancelled", Now);

        var error = Assert.Throws<InvalidOperationException>(
            () => Payment.CreateRefundAttempt(Tenant, Order, original, 10000, "refund-1", "host_settled", Now));
        Assert.Equal("payment.refund_provider_unknown", error.Message);
    }

    [Fact]
    public void MarkRefundConfirmed_FromPending_EmitsPaymentRefundConfirmed()
    {
        var original = RefundOwedCharge();
        var attempt = Payment.CreateRefundAttempt(Tenant, Order, original, 10000, "refund-1", "host_settled", Now);

        attempt.MarkRefundConfirmed(Now);

        Assert.Equal(PaymentStatus.Completed, attempt.Status);
        Assert.Single(attempt.DomainEvents.OfType<PaymentRefundConfirmed>());
        // The original charge row is untouched by this call — ruling #1.
        Assert.Equal(PaymentStatus.RefundOwed, original.Status);
    }

    [Fact]
    public void MarkRefundRejected_FromPending_EmitsPaymentRefundRejected()
    {
        var original = RefundOwedCharge();
        var attempt = Payment.CreateRefundAttempt(Tenant, Order, original, 10000, "refund-1", "host_settled", Now);

        attempt.MarkRefundRejected("insufficient_funds", Now);

        Assert.Equal(PaymentStatus.RefundFailed, attempt.Status);
        Assert.Equal("insufficient_funds", attempt.FailureCode);
        Assert.Single(attempt.DomainEvents.OfType<PaymentRefundRejected>());
        Assert.Equal(PaymentStatus.RefundOwed, original.Status);
    }

    [Fact]
    public void MarkRefundConfirmed_OnNonRefundKindRow_Throws()
    {
        var charge = RefundOwedCharge();

        var error = Assert.Throws<InvalidOperationException>(() => charge.MarkRefundConfirmed(Now));
        Assert.Equal("payment.refund_confirm_requires_refund_kind", error.Message);
    }

    [Fact]
    public void MarkRefundRejected_OnNonRefundKindRow_Throws()
    {
        var charge = RefundOwedCharge();

        var error = Assert.Throws<InvalidOperationException>(() => charge.MarkRefundRejected("code", Now));
        Assert.Equal("payment.refund_reject_requires_refund_kind", error.Message);
    }

    [Fact]
    public void AnUnresolvedOutcome_LeavesTheAttemptPending()
    {
        // Ruling #6 — an ambiguous provider outcome is never mapped to a transition at all; the attempt
        // simply stays Pending until the reconciliation worker resolves it. No domain call to make here.
        var original = RefundOwedCharge();
        var attempt = Payment.CreateRefundAttempt(Tenant, Order, original, 10000, "refund-1", "host_settled", Now);

        Assert.Equal(PaymentStatus.Pending, attempt.Status);
    }
}
