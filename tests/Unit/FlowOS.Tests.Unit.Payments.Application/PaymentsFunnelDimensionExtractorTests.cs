// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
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
        var message = MessageFor(new PaymentExpired(Tenant, PaymentId.New(), "order-1", Now, provider));

        Assert.Equal((expected, "Expired"), Extract(message));
    }

    [Theory]
    [InlineData(PaymentProvider.Monobank, "Monobank")]
    [InlineData(PaymentProvider.PrivatBankTerminal, "POS")]
    public void PaymentCreatedAndAccepted_AreCountedAgainstTheirOwnRail(PaymentProvider provider, string expected)
    {
        var created = MessageFor(new PaymentCreated(
            Tenant, PaymentId.New(), "order-1", PaymentClientId.ForCrmClient(Guid.NewGuid()), 10000, "Class", Now, provider));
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

    [Fact]
    public void AnEventTypeItDoesNotKnow_IsDeclined()
    {
        var message = OutboxMessage.For(Tenant, "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed", "{}", Now);

        Assert.False(_extractor.TryExtract(message, out var provider, out var outcome));
        Assert.Equal(string.Empty, provider);
        Assert.Equal(string.Empty, outcome);
    }
}
