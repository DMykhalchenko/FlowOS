using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// ADR-0017 / #3442 — a Payment is now one settlement row against an order, and what KIND of settlement it
// is decides what a zero amount means. A charge of nothing is still meaningless; a comp of nothing is a
// free class the host waived, and refusing to record it is the defect (#3416): with no row at all, a
// host-added participant is indistinguishable from an abandoned checkout.
public sealed class PaymentSettlementKindTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    private static Payment Create(long kopecks, SettlementKind kind)
        => Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", kopecks, "Хатха-йога", kind);

    [Fact]
    public void DefaultsToCharge_WhenNoKindIsGiven()
    {
        var payment = Payment.Create(Tenant, OrderId.New(), Client, "order-1", 30000, "Хатха-йога");

        Assert.Equal(SettlementKind.Charge, payment.Kind);
    }

    [Fact]
    public void AFullAmountComp_IsRecordable()
    {
        var payment = Create(30000, SettlementKind.Comp);
        payment.Accept("comp", DateTimeOffset.UtcNow);

        Assert.Equal(SettlementKind.Comp, payment.Kind);
        Assert.Equal(PaymentStatus.Accepted, payment.Status);
    }

    // The guard that used to reject this outright, for every kind.
    [Theory]
    [InlineData(SettlementKind.Comp)]
    [InlineData(SettlementKind.WriteOff)]
    public void AZeroAmountRow_IsRecordable_ForAKindThatMovesNoMoney(SettlementKind kind)
    {
        var payment = Create(0, kind);

        Assert.Equal(0, payment.AmountKopecks);
    }

    [Theory]
    [InlineData(SettlementKind.Charge)]
    [InlineData(SettlementKind.Cash)]
    public void AZeroAmountRow_IsStillRefused_ForAKindThatCollectsMoney(SettlementKind kind)
    {
        var error = Assert.Throws<InvalidOperationException>(() => Create(0, kind));

        Assert.Equal("payment.amount_invalid", error.Message);
    }

    [Fact]
    public void ANegativeAmount_IsRefusedForEveryKind()
    {
        foreach (var kind in Enum.GetValues<SettlementKind>())
        {
            var error = Assert.Throws<InvalidOperationException>(() => Create(-1, kind));
            Assert.Equal("payment.amount_invalid", error.Message);
        }
    }

    // The provider-facing reference stays the one identifier that leaves FlowOS, and it is what a callback
    // matches on — separate from the order the row settles.
    [Fact]
    public void CarriesItsOrderAndItsProviderReferenceSeparately()
    {
        var orderId = OrderId.New();
        var payment = Payment.Create(Tenant, orderId, Client, "booking-abc", 30000, "Хатха-йога");

        Assert.Equal(orderId, payment.OrderId);
        Assert.Equal("booking-abc", payment.ProviderOrderRef);
    }
}
