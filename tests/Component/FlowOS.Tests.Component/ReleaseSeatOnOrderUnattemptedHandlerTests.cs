using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #5566 — the seat whose checkout never started. Its two siblings are both driven by a Payment row's own
// event, so a booking with ZERO payment rows reached neither of them and was never re-examined by anything:
// confirmed, holding a seat against class capacity, with an order owing the class price. Measured that way
// on production.
//
// The payload is produced by SERIALIZING THE REAL OrderAbandonedWithoutAttempt event, never hand-written,
// so a rename or a re-shaped value object breaks this test before it breaks the live drain — and in
// particular so the SubjectRef/OrderId confusion this handler's override exists to avoid cannot pass here.
public sealed class ReleaseSeatOnOrderUnattemptedHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _bookingId = Guid.NewGuid();
    private readonly Guid _slotId = Guid.NewGuid();
    private readonly Guid _clientId = Guid.NewGuid();

    private const long OrderKopecks = 30000;

    private readonly Order _order;

    public ReleaseSeatOnOrderUnattemptedHandlerTests() =>
        _order = Order.Create(
            _tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()),
            BookingPaymentOrderId.For(_bookingId), OrderKopecks, "Ранкова практика", DateTimeOffset.UtcNow);

    // The bug itself. Under Required + ReleaseOnExpiry a seat that owes money and never started a payment
    // must come back to the class — and before this handler existed nothing in the system could reach it,
    // because there was no Payment row for any sweep to key on.
    [Fact]
    public async Task RequiredPolicy_ReleaseOnExpiry_ReleasesASeatThatNeverStartedAPayment()
    {
        var booking = ConfirmedBooking();
        var bookings = BookingRepository(booking);

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry)
            .HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal("payment_never_started", booking.CancellationReasonCode);
        await bookings.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // Owner ruling 2026-08-05 (#3639): under Off/Optional an unpaid booking is a legal state — the student
    // pays at the desk. Putting booking orders back into the sweep's scope means this handler now sees every
    // one of those, so the timing gate is what keeps an ordinary book-then-pay studio unharmed by it.
    [Theory]
    [InlineData(PaymentTimingPolicy.Off)]
    [InlineData(PaymentTimingPolicy.Optional)]
    public async Task TimingPolicyNotRequired_NeverReleases(PaymentTimingPolicy timing)
    {
        var bookings = BookingRepository(ConfirmedBooking());

        await Handler(bookings, timing, PaymentExpirySeatPolicy.ReleaseOnExpiry)
            .HandleAsync(Message(), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(PaymentExpirySeatPolicy.HoldUntilClassStart)]
    [InlineData(PaymentExpirySeatPolicy.NotifyHostOnly)]
    public async Task RequiredPolicy_NonReleaseSeatPolicy_DoesNotRelease(PaymentExpirySeatPolicy seatPolicy)
    {
        var bookings = BookingRepository(ConfirmedBooking());

        await Handler(bookings, PaymentTimingPolicy.Required, seatPolicy)
            .HandleAsync(Message(), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The event names BOTH an OrderId (the Payments-side aggregate id) and a SubjectRef (what the order
    // stands for). Reading the first would parse false on every event and do nothing at all — working
    // correctly and doing nothing are indistinguishable from outside, which is the whole shape of this bug.
    [Fact]
    public async Task TheSubjectRef_IsWhatIdentifiesTheBooking_NotTheOrderId()
    {
        var booking = ConfirmedBooking();
        var bookings = BookingRepository(booking);
        var payload = JsonSerializer.Serialize(new OrderAbandonedWithoutAttempt(
            _tenant, _order.Id, BookingPaymentOrderId.For(_bookingId), DateTimeOffset.UtcNow));

        Assert.Contains(_order.Id.Value.ToString(), payload);

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry)
            .HandleAsync(OutboxMessage.For(_tenant, EventType, payload, DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
    }

    // Every announced order reaches every subscriber, so a membership purchase's abandonment is ordinary
    // traffic here and must not be mistaken for a booking to cancel.
    [Fact]
    public async Task AMembershipSubjectRef_IsANoOp()
    {
        var bookings = BookingRepository(ConfirmedBooking());
        var payload = JsonSerializer.Serialize(new OrderAbandonedWithoutAttempt(
            _tenant, _order.Id, MembershipPurchaseOrderId.For(Guid.NewGuid()), DateTimeOffset.UtcNow));

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry)
            .HandleAsync(OutboxMessage.For(_tenant, EventType, payload, DateTimeOffset.UtcNow), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The premise of this trigger is an ABSENCE measured by the sweep's SELECT, and an absence can stop
    // being true before the outbox row drains: the student returns and pays, or the studio takes cash at the
    // desk. Cancelling then destroys money the studio legitimately holds.
    [Fact]
    public async Task AnOrderSettledBeforeTheAnnouncementDrains_LeavesTheSeatAlone()
    {
        var bookings = BookingRepository(ConfirmedBooking());
        var cash = Payment.Create(_tenant, _order.Id, PaymentClientId.ForCrmClient(_clientId),
            "desk-" + Guid.NewGuid(), OrderKopecks, "Ранкова практика", SettlementKind.Cash);
        cash.MarkCompleted("{}", DateTimeOffset.UtcNow);

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry, cash)
            .HandleAsync(Message(), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // A payment started between the sweep and the drain. The seat belongs to that attempt until IT ends,
    // and when it does its own event brings the seat back here through one of the two older routes.
    [Fact]
    public async Task APaymentStartedBeforeTheAnnouncementDrains_LeavesTheSeatAlone()
    {
        var bookings = BookingRepository(ConfirmedBooking());
        var pending = Payment.Create(_tenant, _order.Id, PaymentClientId.ForCrmClient(_clientId),
            BookingPaymentOrderId.For(_bookingId), OrderKopecks, "Ранкова практика", provider: PaymentProvider.LiqPay);

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry, pending)
            .HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(PaymentStatus.Pending, pending.Status);
        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // A REFUSED attempt made after the sweep measured the absence. It must not release the seat: the #3845
    // grace window exists so a client whose card was declined can reach for a second one, and it is
    // PaymentAbandonmentLapsed — not this event — that ends that window. Neither of the base's two gates
    // catches a Failed row, which is why this route disqualifies on any row at all.
    [Fact]
    public async Task ARefusedAttemptMadeAfterTheSweep_LeavesTheSeatAlone()
    {
        var bookings = BookingRepository(ConfirmedBooking());
        var refused = Payment.Create(_tenant, _order.Id, PaymentClientId.ForCrmClient(_clientId),
            BookingPaymentOrderId.For(_bookingId), OrderKopecks, "Ранкова практика", provider: PaymentProvider.LiqPay);
        refused.MarkFailed("{}", "card_declined", DateTimeOffset.UtcNow);

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry, refused)
            .HandleAsync(Message(), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The first ticks after this ships announce the whole back-history of orders that were never paid
    // online, including bookings for classes that happened months ago. Booking.Cancel REFUSES past its
    // deadline, and a throw in a drain is not a no-op: the outbox row fails, retries forever, and takes
    // every co-subscriber of that message with it. There is also no seat left to give back.
    [Fact]
    public async Task AClassThatHasAlreadyStarted_IsSkippedRatherThanThrowing()
    {
        var booking = ConfirmedBooking();
        var bookings = BookingRepository(booking);

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry,
                classStartUtc: DateTimeOffset.UtcNow.AddDays(-30))
            .HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // At-least-once delivery: the same announcement drains again after the seat is already gone.
    [Fact]
    public async Task BookingAlreadyCancelled_IsANoOp()
    {
        var booking = ConfirmedBooking();
        booking.Cancel(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), TimeSpan.Zero, "client_request");
        var bookings = BookingRepository(booking);

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry)
            .HandleAsync(Message(), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private const string EventType = "FlowOS.Modules.Payments.Domain.Events.OrderAbandonedWithoutAttempt";

    private OutboxMessage Message() =>
        OutboxMessage.For(
            _tenant,
            EventType,
            JsonSerializer.Serialize(new OrderAbandonedWithoutAttempt(
                _tenant, _order.Id, BookingPaymentOrderId.For(_bookingId), DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private Booking ConfirmedBooking()
    {
        var booking = Booking.Create(
            _tenant, new BookingClientId(_clientId), new BookingSlotId(_slotId),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddDays(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        return booking;
    }

    private ReleaseSeatOnOrderUnattemptedHandler Handler(
        IBookingRepository bookings, PaymentTimingPolicy timing, PaymentExpirySeatPolicy seatPolicy,
        params Payment[] attempts)
        => Handler(bookings, timing, seatPolicy, DateTimeOffset.UtcNow.AddDays(1), attempts);

    private ReleaseSeatOnOrderUnattemptedHandler Handler(
        IBookingRepository bookings, PaymentTimingPolicy timing, PaymentExpirySeatPolicy seatPolicy,
        DateTimeOffset classStartUtc, params Payment[] attempts)
    {
        var policies = Substitute.For<ITenantPaymentPolicyRepository>();
        policies.FindByTenantAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(TenantPaymentPolicy.Create(_tenant, timing, DateTimeOffset.UtcNow, seatPolicy));

        // CreateHistoricalFixture rather than Create, and for both cases rather than only the past one:
        // Create refuses a start in the past (#3351 left this door open for exactly the fixture that has to
        // represent a class which already happened), and using one factory for both keeps the two cases
        // differing in nothing but the clock — which is the thing under test.
        var slot = FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlot.CreateHistoricalFixture(
            _tenant, "Ранкова практика",
            new FlowOS.Modules.Scheduling.Domain.ValueObjects.TimeRange(classStartUtc, classStartUtc.AddHours(1)),
            10, "Hatha", FlowOS.Modules.Scheduling.Domain.ValueObjects.HallId.New(), priceKopecks: 30000);
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetByIdsAsync(_tenant, Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns([slot]);

        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(_tenant, BookingPaymentOrderId.For(_bookingId), Arg.Any<CancellationToken>())
            .Returns(_order);

        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByOrderAsync(_order.Id, _tenant, Arg.Any<CancellationToken>()).Returns(attempts);

        var handler = new ReleaseSeatOnOrderUnattemptedHandler(
            new GetPaymentTimingPolicyQueryHandler(policies),
            new GetPaymentExpirySeatPolicyQueryHandler(policies),
            bookings,
            new GetSlotsByIdsQueryHandler(slots),
            new CancelBookingHandler(bookings),
            orders,
            payments,
            NullLogger<ReleaseSeatOnOrderUnattemptedHandler>.Instance);

        Assert.Equal(EventType, handler.EventType);
        return handler;
    }

    /// <summary>
    /// Answers for THIS booking id and returns null for any other, rather than handing the same booking to
    /// whatever is asked for. A repository that answers everything would let a handler reading the wrong
    /// field out of the event still find "the" booking and cancel it, and the test named for that confusion
    /// would pass through the very mutation it exists to catch.
    ///
    /// The aggregate's own id is accepted alongside the one the event names because CancelBookingHandler
    /// re-reads by <c>booking.Id</c>, which <c>Booking.Create</c> mints for itself — a second lookup, not a
    /// second subject.
    /// </summary>
    private IBookingRepository BookingRepository(Booking booking)
    {
        var repo = Substitute.For<IBookingRepository>();
        repo.FindAsync(
                Arg.Is<BookingId>(id => id.Value == _bookingId || id == booking.Id),
                Arg.Any<TenantId>(),
                Arg.Any<CancellationToken>())
            .Returns(booking);
        return repo;
    }
}
