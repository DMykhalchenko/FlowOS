using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #7323 — the «Оплатіть до» deadline. One rule, one place: only Required, with something owed and a class
// still ahead, has a deadline, and it is the class start.
public sealed class OrderPayByTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = Now.AddDays(3);

    [Fact]
    public void Required_WithSomethingOwed_IsTheClassStart()
        => Assert.Equal(ClassStart, OrderPayBy.For(PaymentTimingPolicy.Required, 25000, ClassStart, Now));

    [Theory]
    [InlineData(PaymentTimingPolicy.Off)]
    [InlineData(PaymentTimingPolicy.Optional)]
    public void OffAndOptional_HaveNoDeadline(PaymentTimingPolicy policy)
        => Assert.Null(OrderPayBy.For(policy, 25000, ClassStart, Now));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NothingOwed_HasNoDeadline(long amount)
        => Assert.Null(OrderPayBy.For(PaymentTimingPolicy.Required, amount, ClassStart, Now));

    [Fact]
    public void AClassThatHasStarted_HasNoDeadline()
    {
        Assert.Null(OrderPayBy.For(PaymentTimingPolicy.Required, 25000, Now, Now));
        Assert.Null(OrderPayBy.For(PaymentTimingPolicy.Required, 25000, Now.AddMinutes(-1), Now));
    }

    [Fact]
    public void OrderCreated_CarriesThePayBy_AndIsTenantScoped()
    {
        var tenant = TenantId.New();
        var order = Order.Create(
            tenant, ConnectionOwner.Studio(tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1",
            25000, "Хатха-йога", Now, payByUtc: ClassStart);

        var created = Assert.Single(order.DomainEvents.OfType<OrderCreated>());
        Assert.Equal(ClassStart, created.PayByUtc);
        Assert.Equal(tenant, created.TenantId);
        Assert.Equal("booking-1", created.SubjectRef);
    }

    [Fact]
    public void OrderCreated_WithoutAPayBy_CarriesNone()
    {
        var tenant = TenantId.New();
        var order = Order.Create(
            tenant, ConnectionOwner.Studio(tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1",
            25000, "Хатха-йога", Now);

        Assert.Null(Assert.Single(order.DomainEvents.OfType<OrderCreated>()).PayByUtc);
    }
}
