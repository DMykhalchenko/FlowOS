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

    // #8150 — the deadline the obligation was given is kept ON THE ORDER, not only on its event and the studio's action item: the student's own row has neither of those.
    [Fact]
    public void TheOrder_KeepsTheDeadlineItWasCreatedWith_AndTheEventCarriesTheSameOne()
    {
        var tenant = TenantId.New();
        var payBy = ClassStart.AddMinutes(-30);

        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-11111111-1111-1111-1111-111111111111",
            25000, "Хатха", Now, payByUtc: payBy);

        Assert.Equal(payBy, order.PayByUtc);
        Assert.Equal(payBy, Assert.Single(order.DomainEvents.OfType<OrderCreated>()).PayByUtc);
    }

    [Fact]
    public void AnOrderCreatedWithNoDeadline_HasNone()
    {
        var tenant = TenantId.New();

        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-11111111-1111-1111-1111-111111111111", 25000, "Хатха", Now);

        Assert.Null(order.PayByUtc);
    }

    // Owner C-1: a released seat can still be offered on from the queue, so the deadline leaves the offer window's lower bound.
    [Fact]
    public void Required_WithReleaseOnExpiry_IsThirtyMinutesBeforeTheStart()
        => Assert.Equal(
            ClassStart.AddMinutes(-30),
            OrderPayBy.For(PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry, 25000, ClassStart, Now));

    [Theory]
    [InlineData(PaymentExpirySeatPolicy.HoldUntilClassStart)]
    [InlineData(PaymentExpirySeatPolicy.NotifyHostOnly)]
    public void Required_WithTheSeatHeld_IsTheClassStart(PaymentExpirySeatPolicy seatPolicy)
        => Assert.Equal(ClassStart, OrderPayBy.For(PaymentTimingPolicy.Required, seatPolicy, 25000, ClassStart, Now));

    // A deadline that is already past is never raised: with less than 30 minutes left it falls back to the start.
    [Theory]
    [InlineData(29)]
    [InlineData(30)]
    [InlineData(1)]
    public void Required_WithReleaseOnExpiry_AClassStartingWithinThirtyMinutes_FallsBackToTheStart(int minutesAhead)
    {
        var soon = Now.AddMinutes(minutesAhead);

        Assert.Equal(soon, OrderPayBy.For(PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry, 25000, soon, Now));
    }

    [Fact]
    public void Required_WithReleaseOnExpiry_AClassThirtyOneMinutesAhead_IsOneMinuteAway()
    {
        var start = Now.AddMinutes(31);

        Assert.Equal(Now.AddMinutes(1), OrderPayBy.For(PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry, 25000, start, Now));
    }

    [Theory]
    [InlineData(PaymentTimingPolicy.Off)]
    [InlineData(PaymentTimingPolicy.Optional)]
    public void OffAndOptional_HaveNoDeadline(PaymentTimingPolicy policy)
        => Assert.Null(OrderPayBy.For(policy, PaymentExpirySeatPolicy.ReleaseOnExpiry, 25000, ClassStart, Now));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NothingOwed_HasNoDeadline(long amount)
        => Assert.Null(OrderPayBy.For(PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry, amount, ClassStart, Now));

    [Fact]
    public void AClassThatHasStarted_HasNoDeadline()
    {
        Assert.Null(OrderPayBy.For(PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry, 25000, Now, Now));
        Assert.Null(OrderPayBy.For(PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry, 25000, Now.AddMinutes(-1), Now));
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
