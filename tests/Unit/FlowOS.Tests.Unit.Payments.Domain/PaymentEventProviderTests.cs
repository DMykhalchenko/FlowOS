// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #5065 — the three PaymentX events raised by provider-AGNOSTIC transitions must carry the rail they
// happened on, because nothing downstream can recover it: their type name says "PaymentX", which the
// analytics funnel read as LiqPay for every rail. Create is the one factory monobank, POS, LiqPay,
// comp and cash all go through; Accept is reached by the offline/comp/reschedule-credit commands; and
// the expiry sweep filters on Status and CreatedAt with no Provider filter at all.
public sealed class PaymentEventProviderTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static Payment Pending(PaymentProvider? provider) =>
        Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 10000, "Test payment",
            provider: provider);

    // #8692 — a refund reverses a charge that settled, so its fixture settles first.
    private static Payment Settled(PaymentProvider? provider)
    {
        var charge = Pending(provider);
        charge.MarkCompleted("callback", Now);
        return charge;
    }

    [Theory]
    [InlineData(PaymentProvider.Monobank)]
    [InlineData(PaymentProvider.LiqPay)]
    [InlineData(PaymentProvider.PrivatBankTerminal)]
    public void Expire_CarriesTheRowsOwnProvider(PaymentProvider provider)
    {
        var payment = Pending(provider);

        payment.Expire(Now);

        Assert.Equal(provider, payment.DomainEvents.OfType<PaymentExpired>().Single().Provider);
    }

    [Theory]
    [InlineData(PaymentProvider.Monobank)]
    [InlineData(PaymentProvider.PrivatBankTerminal)]
    public void Create_CarriesTheRowsOwnProvider(PaymentProvider provider)
    {
        var payment = Pending(provider);

        Assert.Equal(provider, payment.DomainEvents.OfType<PaymentCreated>().Single().Provider);
    }

    [Fact]
    public void Accept_CarriesTheRowsOwnProvider()
    {
        var payment = Pending(PaymentProvider.Monobank);

        payment.Accept("card", Now);

        Assert.Equal(PaymentProvider.Monobank, payment.DomainEvents.OfType<PaymentAccepted>().Single().Provider);
    }

    // The fourth provider-agnostic transition, and the one #5065's review caught: a refusal is set by the
    // monobank and POS paths as readily as the LiqPay one, and GetLapsedFailuresAsync sweeps by
    // Status/FailedAt with no Provider filter — so a monobank refusal that runs out its grace window is a
    // monobank abandonment, not an unattributed one.
    [Fact]
    public void LapseAfterFailure_CarriesTheRowsOwnProvider()
    {
        var payment = Pending(PaymentProvider.Monobank);
        payment.MarkFailed("declined", "{}", Now);

        payment.LapseAfterFailure(Now.AddMinutes(30));

        Assert.Equal(
            PaymentProvider.Monobank,
            payment.DomainEvents.OfType<PaymentAbandonmentLapsed>().Single().Provider);
    }

    // A settlement that never reached a real-money provider says so, rather than being counted against
    // whichever rail the event type happens to be named after. Cash and comp are the ordinary case here,
    // not an edge one — RecordOfflinePaymentCommand and RecordCompCommand both land in Accept.
    [Fact]
    public void ARailWithNoProvider_LeavesTheEventsProviderNull()
    {
        var payment = Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 10000,
            "Cash at the door", SettlementKind.Cash);

        payment.Accept("cash", Now);

        Assert.Null(payment.DomainEvents.OfType<PaymentCreated>().Single().Provider);
        Assert.Null(payment.DomainEvents.OfType<PaymentAccepted>().Single().Provider);
    }

    // A refund attempt is dispatched to the charge's provider (CreateRefundAttempt refuses a charge with
    // none), so its own PaymentCreated must name that provider and not fall back to null.
    [Fact]
    public void ARefundAttempt_CarriesTheChargesProvider()
    {
        var charge = Settled(PaymentProvider.Monobank);

        var refund = Payment.CreateRefundAttempt(Tenant, charge.OrderId, charge, 5000,
            $"refund-{Guid.NewGuid():N}", "client cancelled", Now);

        Assert.Equal(PaymentProvider.Monobank, refund.DomainEvents.OfType<PaymentCreated>().Single().Provider);
    }

    // #5077 — the SettlementKind is the second fact that is not recoverable downstream: the analytics
    // projector reads a durable outbox row long after the aggregate is gone, and both a checkout and a
    // refund attempt raise PaymentCreated. The event must therefore say which row it describes, and say the
    // SAME thing the row says — an event that could disagree with its own aggregate is the defect.
    [Theory]
    [InlineData(SettlementKind.Charge)]
    [InlineData(SettlementKind.Cash)]
    [InlineData(SettlementKind.Comp)]
    public void PaymentCreated_CarriesTheKindOfTheRowItDescribes(SettlementKind kind)
    {
        var payment = Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 10000,
            "Class", kind);

        Assert.Equal(kind, payment.DomainEvents.OfType<PaymentCreated>().Single().Kind);
        Assert.Equal(payment.Kind, payment.DomainEvents.OfType<PaymentCreated>().Single().Kind);
    }

    // #5081 — the same fact on the expiry event, and for the same reason: the expiry sweep has no Kind
    // filter, so a stuck refund attempt is reaped exactly like a stale checkout and nothing downstream
    // could tell the two apart once the aggregate was gone.
    [Fact]
    public void Expire_CarriesTheRowsKind_SoALapsedRefundIsDistinguishable()
    {
        var charge = Pending(PaymentProvider.Monobank);
        var refund = Payment.CreateRefundAttempt(Tenant, charge.OrderId, Settled(PaymentProvider.Monobank), 5000,
            $"refund-{Guid.NewGuid():N}", "client cancelled", Now);

        charge.Expire(Now);
        refund.Expire(Now);

        Assert.Equal(SettlementKind.Charge, charge.DomainEvents.OfType<PaymentExpired>().Single().Kind);
        Assert.Equal(SettlementKind.Refund, refund.DomainEvents.OfType<PaymentExpired>().Single().Kind);
    }

    [Fact]
    public void ARefundAttempt_CarriesTheRefundKind_NotTheChargesKind()
    {
        var charge = Settled(PaymentProvider.Monobank);

        var refund = Payment.CreateRefundAttempt(Tenant, charge.OrderId, charge, 5000,
            $"refund-{Guid.NewGuid():N}", "client cancelled", Now);

        Assert.Equal(SettlementKind.Charge, charge.DomainEvents.OfType<PaymentCreated>().Single().Kind);
        Assert.Equal(SettlementKind.Refund, refund.DomainEvents.OfType<PaymentCreated>().Single().Kind);
    }
}
