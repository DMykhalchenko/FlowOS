// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #8074 (DEC-455) — the checkout opened right after a booking never charges the list price while the client's coupon has yet to be counted.
public sealed class BookingCouponChargeTests
{
    private const long ListPrice = 50_000;
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _client = Guid.NewGuid();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();
    private readonly IDiscountCouponRepository _coupons = Substitute.For<IDiscountCouponRepository>();
    private readonly FlowOS.Modules.CRM.Application.Queries.IClientRepository _clients = Substitute.For<FlowOS.Modules.CRM.Application.Queries.IClientRepository>();

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;

        // The wait for the order costs a test nothing.
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, TimeSpan.Zero, period);
    }

    private Task<long?> ResolveAsync(SlotOwner? owner = null)
    {
        var (services, booking) = Host();
        return new BookingCouponCharge(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<BookingCouponCharge>.Instance)
            .ResolveAsync(_tenant, booking.Id.Value, owner ?? SlotOwner.Studio(_tenant), ListPrice, CancellationToken.None);
    }

    private (ServiceProvider Services, BookingAggregate Booking) Host()
    {
        var booking = BookingAggregate.Create(_tenant, new BookingClientId(_client), BookingSlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now);
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindAsync(booking.Id, _tenant, Arg.Any<CancellationToken>()).Returns(booking);
        var services = new ServiceCollection();
        services.AddSingleton(bookings);
        services.AddSingleton(_coupons);
        services.AddSingleton(_orders);
        services.AddSingleton(_clients);
        services.AddSingleton(Substitute.For<IPaymentRepository>());
        services.AddSingleton<TimeProvider>(new FixedClock());
        services.AddScoped<GetPaymentStatusByOrderIdQueryHandler>();
        return (services.BuildServiceProvider(), booking);
    }

    private void GiveCoupon() =>
        _coupons.FindUsableAsync(_tenant, _client, Now, Arg.Any<CancellationToken>()).Returns(DiscountCoupon.Issue(_tenant, _client, 10, Guid.NewGuid(), Now));

    private void OrderOwes(long kopecks) =>
        _orders.FindBySubjectRefAsync(_tenant, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
            Order.Create(_tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(_client), call.ArgAt<string>(1), kopecks, "Хатха", Now));

    [Fact]
    public async Task NoCoupon_NoOrderYet_IsTheListPrice() => Assert.Equal(ListPrice, await ResolveAsync());

    [Fact]
    public async Task ACoupon_WithNoOrderYet_IsUnknown_NotTheListPrice()
    {
        GiveCoupon();

        Assert.Null(await ResolveAsync());
    }

    // The class page reads the status first: the order commits right after that read and spends the coupon, so the coupon check answers «none».
    [Fact]
    public async Task AnOrderCommittedBetweenTheStatusAndTheCouponRead_IsReadAgain_NotPricedFromTheList()
    {
        var (services, booking) = Host();
        var before = await services.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(_tenant, BookingPaymentOrderId.For(booking.Id.Value)), CancellationToken.None);
        Assert.Null(before.OutstandingKopecks);
        OrderOwes(45_000);

        var (status, isDiscounted) = await BookingCouponCharge.WithPriceKnownAsync(services, _tenant, before, booking, SlotOwner.Studio(_tenant), CancellationToken.None);

        Assert.Equal(45_000, FlowOS.Web.Scheduling.EventDetailClient.ChargeKopecks(status, isDiscounted, ListPrice));
    }

    // #13818 — the price named before the booking is the price its order will carry.
    [Theory]
    [InlineData(false, true, true, 45_000L)]
    [InlineData(true, true, true, null)]    // a teacher's own class
    [InlineData(false, false, true, null)]  // nobody of this space
    [InlineData(false, true, false, null)]  // no coupon
    public async Task TheOfferBeforeABooking_IsThePriceWithTheCoupon_OnlyWhereTheOrderTakesOne(bool teachersClass, bool isClient, bool hasCoupon, long? expected)
    {
        var actor = PlatformActorId.New();
        var client = FlowOS.Modules.CRM.Domain.Aggregates.Client.CreateLinked(_tenant, actor, "student@example.com");
        if (isClient)
            _clients.FindByLinkedActorAsync(_tenant, actor, Arg.Any<CancellationToken>()).Returns(client);
        if (hasCoupon)
            _coupons.FindUsableAsync(_tenant, client.Id.Value, Now, Arg.Any<CancellationToken>()).Returns(DiscountCoupon.Issue(_tenant, client.Id.Value, 10, Guid.NewGuid(), Now));
        var charge = new BookingCouponCharge(Host().Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<BookingCouponCharge>.Instance);

        var offer = await charge.FindOfferAsync(
            _tenant, actor, teachersClass ? SlotOwner.Practitioner(PlatformActorId.New()) : SlotOwner.Studio(_tenant), ListPrice, CancellationToken.None);

        Assert.Equal(expected, offer?.PriceKopecks);
        Assert.Equal(expected is null ? null : 10, offer?.Percent);
    }

    // Found live: the background worker held the booking's event, the inline drain skipped it, and the page read «booked» with no way to pay.
    [Fact]
    public async Task AnOrderThatComesAMomentLater_IsWaitedFor()
    {
        GiveCoupon();
        var reads = 0;
        _orders.FindBySubjectRefAsync(_tenant, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call => ++reads < 5
            ? null
            : Order.Create(_tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(_client), call.ArgAt<string>(1), 45_000, "Хатха", Now));

        Assert.Equal(45_000, await ResolveAsync());
    }

    [Theory]
    [InlineData(45_000)]
    [InlineData(0)]
    public async Task AnOrder_IsChargedAsItStands(long owed)
    {
        OrderOwes(owed);

        Assert.Equal(owed, await ResolveAsync());
    }

    [Fact]
    public async Task ATeachersOwnClass_TakesNoCouponOfTheStudio()
    {
        GiveCoupon();

        Assert.Equal(ListPrice, await ResolveAsync(SlotOwner.Practitioner(PlatformActorId.New())));
    }
}
