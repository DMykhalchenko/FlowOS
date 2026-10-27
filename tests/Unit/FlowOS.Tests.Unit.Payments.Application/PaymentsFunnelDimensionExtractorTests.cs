// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Analytics;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5065 — a monobank or POS expiry counted as a LiqPay expiry is not a rounding error in the funnel:
// the studio is shown abandonment on a rail it has no connection for, and reads zero on the rail that
// actually took the money.
//
// The payloads here are serialized by the SAME call the outbox interceptor makes
// (JsonSerializer.Serialize(evt, type), default options) rather than hand-written, so a test that
// passes cannot be passing against a shape production never writes. The one hand-written payload is
// the LEGACY case, which is exactly a shape production no longer writes.
public sealed class PaymentsFunnelDimensionExtractorTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly PaymentsFunnelDimensionExtractor _extractor = new();

    private static OutboxMessage MessageFor(object domainEvent) =>
        OutboxMessage.For(
            Tenant,
            domainEvent.GetType().FullName!,
            JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
            Now);

    private (string Provider, string Outcome) Extract(OutboxMessage message)
    {
        Assert.True(_extractor.TryExtract(message, out var provider, out var outcome));
        return (provider, outcome);
    }

    [Theory]
    [InlineData(PaymentProvider.Monobank, "Monobank")]
    [InlineData(PaymentProvider.LiqPay, "LiqPay")]
    [InlineData(PaymentProvider.PrivatBankTerminal, "POS")]
    public void PaymentExpired_IsCountedAgainstTheRailThatTookTheMoney(PaymentProvider provider, string expected)
    {
        var message = MessageFor(new PaymentExpired(Tenant, PaymentId.New(), "order-1", Now, provider, SettlementKind.Charge));

        Assert.Equal((expected, "Expired"), Extract(message));
    }

    [Theory]
    [InlineData(PaymentProvider.Monobank, "Monobank")]
    [InlineData(PaymentProvider.PrivatBankTerminal, "POS")]
    public void PaymentCreatedAndAccepted_AreCountedAgainstTheirOwnRail(PaymentProvider provider, string expected)
    {
        var created = MessageFor(new PaymentCreated(
            Tenant, PaymentId.New(), "order-1", PaymentClientId.ForCrmClient(Guid.NewGuid()), 10000, "Class", Now, provider,
            SettlementKind.Charge));
        var accepted = MessageFor(new PaymentAccepted(Tenant, PaymentId.New(), "order-1", "card", Now, provider));

        Assert.Equal((expected, "Created"), Extract(created));
        Assert.Equal((expected, "Accepted"), Extract(accepted));
    }

    [Theory]
    [InlineData(PaymentProvider.Monobank, "Monobank")]
    [InlineData(PaymentProvider.PrivatBankTerminal, "POS")]
    public void PaymentAbandonmentLapsed_IsCountedAgainstTheRailThatRefused(PaymentProvider provider, string expected)
    {
        var message = MessageFor(new PaymentAbandonmentLapsed(Tenant, PaymentId.New(), "order-1", Now, provider));

        Assert.Equal((expected, "AbandonmentLapsed"), Extract(message));
    }

    // Cash and comp reach Accept with no provider at all. "Unknown" is the honest bucket; counting them
    // as LiqPay is what this issue is about.
    [Fact]
    public void ASettlementWithNoProvider_IsUnknown_NotLiqPay()
    {
        var message = MessageFor(new PaymentAccepted(Tenant, PaymentId.New(), "order-1", "cash", Now, Provider: null));

        Assert.Equal(("Unknown", "Accepted"), Extract(message));
    }

    // Rows written before the provider was on these events. They must still count, and must not be
    // attributed to a rail nobody recorded.
    [Fact]
    public void ALegacyPayloadWithoutTheProviderProperty_IsUnknown_AndStillCounted()
    {
        var message = OutboxMessage.For(
            Tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentExpired",
            """{"TenantId":{"Value":"00000000-0000-0000-0000-000000000001"},"OrderId":"order-1"}""",
            Now);

        Assert.Equal(("Unknown", "Expired"), Extract(message));
    }

    // The outcome is knowable from the type alone, so a payload the extractor cannot read must cost the
    // PROVIDER dimension only. Throwing here would make AnalyticsProjector treat the row as declined and
    // drop the outcome too.
    [Fact]
    public void AnUnreadablePayload_LosesTheProvider_ButNotTheOutcome()
    {
        var message = OutboxMessage.For(
            Tenant, "FlowOS.Modules.Payments.Domain.Events.PaymentExpired", "{ not json", Now);

        Assert.Equal(("Unknown", "Expired"), Extract(message));
    }

    // The other half of the split: where the event TYPE really does name the rail, nothing is read from
    // the payload and the answer is unchanged by this fix.
    [Fact]
    public void ProviderSpecificEventTypes_StayTypeDerived()
    {
        var monobank = MessageFor(new MonobankPaymentCompleted(Tenant, PaymentId.New(), "order-1", new MonobankInvoiceId("inv-1"), Now));
        var pos = MessageFor(new PosChargeCompleted(Tenant, PaymentId.New(), "order-1", Now));

        Assert.Equal(("Monobank", "Completed"), Extract(monobank));
        Assert.Equal(("POS", "Completed"), Extract(pos));
    }

    // #5077 — the two facts PaymentCreated carries. A refund attempt goes through the same factory-shaped
    // event a checkout does, so counting it as Created inflated every provider's Created figure by that
    // studio's refund count and with it every conversion and abandonment number derived from Created.
    //
    // Both events here come out of the real aggregate rather than being hand-built, so the test cannot
    // pass against a Kind production never writes — and the charge case is the CONTROL: if the split were
    // broken the other way (everything RefundCreated, or the property never read), one of these two fails.
    [Theory]
    [InlineData(PaymentProvider.LiqPay, "LiqPay")]
    [InlineData(PaymentProvider.Monobank, "Monobank")]
    [InlineData(PaymentProvider.PrivatBankTerminal, "POS")]
    public void ARefundAttempt_GetsItsOwnOutcome_OnTheRailItReverses(PaymentProvider provider, string expected)
    {
        var charge = Payment.Create(Tenant, OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()),
            $"order-{Guid.NewGuid():N}", 10000, "Class", provider: provider);
        charge.MarkCompleted("callback", Now);
        var refund = Payment.CreateRefundAttempt(Tenant, charge.OrderId, charge, 5000,
            $"refund-{Guid.NewGuid():N}", "client cancelled", Now);

        var chargeCreated = MessageFor(charge.DomainEvents.OfType<PaymentCreated>().Single());
        var refundCreated = MessageFor(refund.DomainEvents.OfType<PaymentCreated>().Single());

        Assert.Equal((expected, "Created"), Extract(chargeCreated));
        Assert.Equal((expected, "RefundCreated"), Extract(refundCreated));
    }

    // A settlement that never reaches a provider is still a checkout-side row, so it keeps Created and only
    // its provider is Unknown. Named separately from the refund case because "Unknown provider" and "not a
    // charge" are two different facts that the funnel must not collapse into one bucket.
    [Fact]
    public void AProviderLessSettlement_KeepsCreated_AndOnlyLosesItsProvider()
    {
        var comp = Payment.Create(Tenant, OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()),
            $"order-{Guid.NewGuid():N}", 0, "Comped class", SettlementKind.Comp);

        Assert.Equal(("Unknown", "Created"), Extract(MessageFor(comp.DomainEvents.OfType<PaymentCreated>().Single())));
    }

    // #5081 — the bucket #5077 deliberately left dirty. A refund attempt is Pending like any checkout, and
    // GetStalePendingAsync filters on Status/CreatedAt with no Kind filter, so PaymentExpiryWorker reaps it
    // and its expiry was counted as a checkout abandonment on the rail the refund was REVERSING. Both
    // events come out of the real aggregate, and the charge case is the control: a fix that turned every
    // expiry into RefundExpired would fail it.
    [Theory]
    [InlineData(PaymentProvider.LiqPay, "LiqPay")]
    [InlineData(PaymentProvider.Monobank, "Monobank")]
    [InlineData(PaymentProvider.PrivatBankTerminal, "POS")]
    public void ALapsedRefundAttempt_IsNotCountedAsCheckoutAbandonment(PaymentProvider provider, string expected)
    {
        var charge = Payment.Create(Tenant, OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()),
            $"order-{Guid.NewGuid():N}", 10000, "Class", provider: provider);
        var settled = Payment.Create(Tenant, charge.OrderId, PaymentClientId.ForCrmClient(Guid.NewGuid()),
            $"order-{Guid.NewGuid():N}", 10000, "Class", provider: provider);
        settled.MarkCompleted("callback", Now);
        var refund = Payment.CreateRefundAttempt(Tenant, charge.OrderId, settled, 5000,
            $"refund-{Guid.NewGuid():N}", "client cancelled", Now);

        charge.Expire(Now);
        refund.Expire(Now);

        Assert.Equal((expected, "Expired"), Extract(MessageFor(charge.DomainEvents.OfType<PaymentExpired>().Single())));
        Assert.Equal((expected, "RefundExpired"), Extract(MessageFor(refund.DomainEvents.OfType<PaymentExpired>().Single())));
    }

    // A PaymentExpired row written before #5081 has no Kind property and must keep counting as Expired,
    // which is where it has always been counted — the same contract #5077 gave Created.
    [Fact]
    public void ALegacyPaymentExpiredWithoutTheKindProperty_StaysExpired()
    {
        var message = OutboxMessage.For(
            Tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentExpired",
            """{"TenantId":{"Value":"00000000-0000-0000-0000-000000000001"},"OrderId":"order-1","Provider":1}""",
            Now);

        Assert.Equal(("Monobank", "Expired"), Extract(message));
    }

    // A PaymentCreated row written before #5077 has no Kind property at all. It must keep counting as
    // Created — which is what it has always been counted as — rather than falling into a third bucket or
    // being declined outright.
    [Fact]
    public void ALegacyPaymentCreatedWithoutTheKindProperty_StaysCreated()
    {
        var message = OutboxMessage.For(
            Tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentCreated",
            """{"TenantId":{"Value":"00000000-0000-0000-0000-000000000001"},"OrderId":"order-1","Provider":1}""",
            Now);

        Assert.Equal(("Monobank", "Created"), Extract(message));
    }

    // #5082 — one checkout, one Created. CreateMonobankInvoiceCommand raises PaymentCreated AND
    // MonobankInvoiceCreated from a single SaveChanges, and while both mapped to Created the Monobank rail
    // counted every checkout twice, halving its apparent conversion rate.
    //
    // POS is the control and the precedent in one: InitiatePosChargeCommand has the identical two-event
    // shape and has always produced Created + Initiated. If this fix had been made by dropping the
    // monobank event instead, the Monobank row below would be missing an outcome POS still has.
    [Fact]
    public void AProviderSideOpeningStep_IsInitiated_NotASecondCreated()
    {
        var monobankCreated = MessageFor(new PaymentCreated(
            Tenant, PaymentId.New(), "order-1", PaymentClientId.ForCrmClient(Guid.NewGuid()), 10000, "Class", Now,
            PaymentProvider.Monobank, SettlementKind.Charge));
        var invoice = MessageFor(new MonobankInvoiceCreated(
            Tenant, PaymentId.New(), "order-1", new MonobankInvoiceId("inv-1"), "https://pay", Now));
        var posCreated = MessageFor(new PaymentCreated(
            Tenant, PaymentId.New(), "order-2", PaymentClientId.ForCrmClient(Guid.NewGuid()), 10000, "Class", Now,
            PaymentProvider.PrivatBankTerminal, SettlementKind.Charge));
        var posInitiated = MessageFor(new PosChargeInitiated(Tenant, PaymentId.New(), "order-2", Now));

        Assert.Equal(("Monobank", "Created"), Extract(monobankCreated));
        Assert.Equal(("Monobank", "Initiated"), Extract(invoice));
        Assert.Equal(("POS", "Created"), Extract(posCreated));
        Assert.Equal(("POS", "Initiated"), Extract(posInitiated));
    }

    [Fact]
    public void AnEventTypeItDoesNotKnow_IsDeclined()
    {
        var message = OutboxMessage.For(Tenant, "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed", "{}", Now);

        Assert.False(_extractor.TryExtract(message, out var provider, out var outcome));
        Assert.Equal(string.Empty, provider);
        Assert.Equal(string.Empty, outcome);
    }
}
