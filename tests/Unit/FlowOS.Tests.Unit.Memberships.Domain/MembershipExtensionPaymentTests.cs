using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// #9826 (D52-M5) — the record that ONE extension of ONE membership was paid for.
public sealed class MembershipExtensionPaymentTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Record_KeepsTheExtensionIdAsItsKey_AndRaisesMembershipExtensionPaidOnce()
    {
        var membership = MembershipId.New();
        var extension = MembershipExtensionId.New();

        var payment = MembershipExtensionPayment.Record(Tenant, membership, extension, 160_000, Now);

        Assert.Equal(extension, payment.Id);
        Assert.Equal(membership, payment.MembershipId);
        Assert.Equal(160_000, payment.AmountKopecks);
        var raised = Assert.IsType<MembershipExtensionPaid>(Assert.Single(payment.DomainEvents));
        Assert.Equal((extension, membership, 160_000L), (raised.ExtensionId, raised.MembershipId, raised.AmountKopecks));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void Record_RefusesAnAmountThatIsNotMoney(long amount)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => MembershipExtensionPayment.Record(Tenant, MembershipId.New(), MembershipExtensionId.New(), amount, Now));

        Assert.Equal("membership.extension_payment_amount_invalid", ex.Message);
    }
}
