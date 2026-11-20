// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Crm;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using BookingBookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using ScheduleSlotId = FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId;

namespace FlowOS.Tests.Component;

// #7486 / DEC-277 item 5, layer 8b — two bookings of one class after a client merge: the one carrying more stays (real money > membership cover > nothing, a tie keeps the
// survivor's), money moves only when both were really paid, and a class that has started keeps both rows. Real aggregates behind substituted repositories.
public sealed class MergedDuplicateBookingResolverTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly BookingClientId Survivor = new(Guid.NewGuid());
    private static readonly BookingClientId Retired = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly List<Payment> _allPayments = [];
    // The class sits far ahead of the real clock (ScheduleSlot.Create refuses a start in the past); the resolver's own clock is the fixed one.
    private static readonly DateTimeOffset ClassStart = new(2100, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly ScheduleSlot _slot = ScheduleSlot.Create(Tenant, "Hatha", new TimeRange(ClassStart, ClassStart.AddHours(1)), 10, "Hatha", HallId.New());

    public MergedDuplicateBookingResolverTests()
    {

        // A stateful read: after a payment moves, the old order no longer lists it, as in the real repository.
        _payments.GetByOrderAsync(Arg.Any<OrderId>(), Tenant, Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IReadOnlyList<Payment>>([.. _allPayments.Where(p => p.OrderId == ci.ArgAt<OrderId>(0))]));
    }

    private MergedDuplicateBookingResolver Build(DateTimeOffset? now = null)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetByIdsAsync(Tenant, Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>([_slot]));
        return new MergedDuplicateBookingResolver(
            _bookings, _orders, _payments, new GetSlotsByIdsQueryHandler(slots), new FixedClock(now ?? Now), NullLogger<MergedDuplicateBookingResolver>.Instance);
    }

    private Booking Book(BookingClientId client, Guid? membershipId = null)
    {
        var booking = Booking.Create(
            Tenant, client, new BookingSlotId(_slot.Id.Value), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: ClassStart, nowUtc: Now.AddDays(-1), membershipId: membershipId);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now.AddDays(-1));
        return booking;
    }

    private Order Paid(Booking booking, out Payment cash)
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(booking.ClientId.Value), BookingPaymentOrderId.For(booking.Id.Value), 30000, "Хатха-йога", Now.AddDays(-1));
        cash = Payment.Create(Tenant, order.Id, PaymentClientId.ForCrmClient(booking.ClientId.Value), $"manual:{Guid.NewGuid():N}", 30000, order.Description, SettlementKind.Cash);
        cash.Accept("cash", Now.AddDays(-1));
        _allPayments.Add(cash);
        _orders.FindBySubjectRefAsync(Tenant, BookingPaymentOrderId.For(booking.Id.Value), Arg.Any<CancellationToken>()).Returns(order);
        return order;
    }

    private void Holds(Booking survivorsBooking, Booking retiredBooking)
    {
        _bookings.FindAllByClientAsync(Tenant, Survivor, Arg.Any<CancellationToken>()).Returns([survivorsBooking]);
        _bookings.GetByIdsAsync(Arg.Any<IReadOnlyCollection<BookingBookingId>>(), Arg.Any<CancellationToken>()).Returns([retiredBooking]);
    }

    [Fact]
    public async Task BothReallyPaid_TheRetiredIsCancelled_ItsPaymentMovesToTheSurvivorsOrder_AndThePairIsReported()
    {
        var kept = Book(Survivor);
        var duplicate = Book(Retired);
        var keptOrder = Paid(kept, out _);
        var duplicateOrder = Paid(duplicate, out var movedCash);
        Holds(kept, duplicate);

        var result = await Build().ResolveAsync(Tenant, Survivor, [duplicate.Id], default);

        Assert.Equal(BookingStatus.Cancelled, duplicate.Status);
        Assert.Equal(BookingStatus.Confirmed, kept.Status);
        Assert.Equal(keptOrder.Id, movedCash.OrderId);
        Assert.True(duplicateOrder.IsVoided);
        Assert.Equal(1, result.Cancelled);
        var pair = Assert.Single(result.DoublePaid);
        Assert.Equal(kept.Id, pair.KeptBookingId);
        Assert.Equal(duplicate.Id, pair.CancelledBookingId);
        Assert.Equal(keptOrder.Id.Value, pair.KeptOrderId);
    }

    [Fact]
    public async Task OnlyTheRetiredWasPaid_TheSurvivorsIsCancelled_AndNothingMoves()
    {
        var kept = Book(Survivor);
        var duplicate = Book(Retired);
        Paid(duplicate, out var cash);
        var originalOrder = cash.OrderId;
        Holds(kept, duplicate);

        var result = await Build().ResolveAsync(Tenant, Survivor, [duplicate.Id], default);

        Assert.Equal(BookingStatus.Cancelled, kept.Status);
        Assert.Equal(BookingStatus.Confirmed, duplicate.Status);
        Assert.Equal(originalOrder, cash.OrderId);
        Assert.Empty(result.DoublePaid);
        Assert.Equal(1, result.Cancelled);
    }

    [Fact]
    public async Task OnlyTheSurvivorWasPaid_TheRetiredIsCancelled()
    {
        var kept = Book(Survivor);
        var duplicate = Book(Retired);
        Paid(kept, out _);
        Holds(kept, duplicate);

        var result = await Build().ResolveAsync(Tenant, Survivor, [duplicate.Id], default);

        Assert.Equal(BookingStatus.Cancelled, duplicate.Status);
        Assert.Equal(BookingStatus.Confirmed, kept.Status);
        Assert.Empty(result.DoublePaid);
    }

    [Fact]
    public async Task AMembershipCoveredBooking_BeatsAnUnpaidOne()
    {
        var kept = Book(Survivor);
        var duplicate = Book(Retired, membershipId: Guid.NewGuid());
        Holds(kept, duplicate);

        await Build().ResolveAsync(Tenant, Survivor, [duplicate.Id], default);

        Assert.Equal(BookingStatus.Cancelled, kept.Status);
        Assert.Equal(BookingStatus.Confirmed, duplicate.Status);
    }

    [Fact]
    public async Task NeitherPaid_ATieKeepsTheSurvivors()
    {
        var kept = Book(Survivor);
        var duplicate = Book(Retired);
        Holds(kept, duplicate);

        await Build().ResolveAsync(Tenant, Survivor, [duplicate.Id], default);

        Assert.Equal(BookingStatus.Cancelled, duplicate.Status);
        Assert.Equal(BookingStatus.Confirmed, kept.Status);
    }

    [Fact]
    public async Task AClassThatHasStarted_KeepsBothBookings()
    {
        var kept = Book(Survivor);
        var duplicate = Book(Retired);
        Holds(kept, duplicate);

        var result = await Build(ClassStart.AddHours(1)).ResolveAsync(Tenant, Survivor, [duplicate.Id], default);

        Assert.Equal(0, result.Cancelled);
        Assert.Equal(BookingStatus.Confirmed, kept.Status);
        Assert.Equal(BookingStatus.Confirmed, duplicate.Status);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
