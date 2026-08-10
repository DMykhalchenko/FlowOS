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

// #3639 — PaymentExpired had no consumer at all: a payment lapsing freed the payment row and left the
// seat held forever. This is the first consumer, and the tenant-policy gate is the point of the bug —
// owner ruling 2026-08-05: releasing is legitimate ONLY when online prepay was Required AND the tenant
// has (or defaults to) ReleaseOnExpiry. Under Off/Optional an unpaid booking is a legal state and must
// never be cancelled for it.
//
// The payload is produced by SERIALIZING THE REAL PaymentExpired EVENT (OrderOnBookingConfirmedHandlerTests'
// own rule) so a rename or re-shaped value object breaks this test before it breaks the live drain.
public sealed class ReleaseSeatOnPaymentExpiryHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _bookingId = Guid.NewGuid();
    private readonly Guid _slotId = Guid.NewGuid();
    private readonly Guid _clientId = Guid.NewGuid();

    [Fact]
    public async Task RequiredPolicy_ReleaseOnExpiry_CancelsTheBooking()
    {
        var booking = ConfirmedBooking();
        var bookings = BookingRepository(booking);

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry)
            .HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal("payment_expired", booking.CancellationReasonCode);
        await bookings.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The bug's exact shape, proven by removing the fix: without a Required+ReleaseOnExpiry gate, EVERY
    // expired payment would try to cancel its booking — including a studio that never opted into online
    // prepay being mandatory. This mutation must fail if the gate is deleted.
    [Theory]
    [InlineData(PaymentTimingPolicy.Off)]
    [InlineData(PaymentTimingPolicy.Optional)]
    public async Task TimingPolicyNotRequired_NeverCancels(PaymentTimingPolicy timing)
    {
        var bookings = BookingRepository(ConfirmedBooking());

        await Handler(bookings, timing, PaymentExpirySeatPolicy.ReleaseOnExpiry)
            .HandleAsync(Message(), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(PaymentExpirySeatPolicy.HoldUntilClassStart)]
    [InlineData(PaymentExpirySeatPolicy.NotifyHostOnly)]
    public async Task RequiredPolicy_NonReleaseSeatPolicy_DoesNotCancel(PaymentExpirySeatPolicy seatPolicy)
    {
        var bookings = BookingRepository(ConfirmedBooking());

        await Handler(bookings, PaymentTimingPolicy.Required, seatPolicy)
            .HandleAsync(Message(), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // At-least-once delivery means this handler WILL see a replay after the booking is already gone
    // (cancelled by the student, or a reschedule moved it on). Must not throw, must not re-cancel.
    [Fact]
    public async Task BookingAlreadyCancelled_IsANoOp()
    {
        var booking = ConfirmedBooking();
        booking.Cancel(DateTimeOffset.UtcNow, booking.ConfirmedAtUtc!.Value.AddDays(1), TimeSpan.Zero, "client_request");
        var bookings = BookingRepository(booking);

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry)
            .HandleAsync(Message(), CancellationToken.None);

        // The Cancel() above was a direct domain call, never persisted — the handler must not call
        // CancelBookingHandler a second time on an already-cancelled booking.
        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // A membership payment or any future non-booking subject ref parses false and must not be treated
    // as a booking to cancel.
    [Fact]
    public async Task NonBookingSubjectRef_IsANoOp()
    {
        var bookings = BookingRepository(ConfirmedBooking());

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry)
            .HandleAsync(Message(orderId: "membership-" + Guid.NewGuid()), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #3819 — the event carries the payment's PROVIDER ORDER REF, which is the booking's subject ref only
    // for the FIRST attempt. The client's first checkout expiring is ORDINARY (PaymentExpiryWorker flips
    // Pending → Expired on a timer), so pressing pay again is a common path, and that attempt's ref carries
    // a ":retry:<hex>" suffix (#3655). Parsing the raw tail as a Guid read that expiry as "not mine": the
    // handler returned without a word and the seat stayed held against class capacity forever.
    [Fact]
    public async Task AnExpiryOnARetryAttempt_StillReleasesTheSeat()
    {
        var booking = ConfirmedBooking();
        var bookings = BookingRepository(booking);
        var retryRef = LiqPayAttemptReference.NewRetryRef(BookingPaymentOrderId.For(_bookingId));

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry)
            .HandleAsync(Message(orderId: retryRef), CancellationToken.None);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        await bookings.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The control for the test above: a retry ref minted under a DIFFERENT subject must still read as "not
    // mine". Without it the fix could pass by making the parser merely permissive — which is the WORSE bug,
    // since this handler cancels a booking: a membership payment lapsing would then release a stranger's seat.
    [Fact]
    public async Task ARetryAttemptOnAMembershipPayment_IsStillNotMine()
    {
        var bookings = BookingRepository(ConfirmedBooking());
        var retryRef = LiqPayAttemptReference.NewRetryRef(MembershipPurchaseOrderId.For(Guid.NewGuid()));

        await Handler(bookings, PaymentTimingPolicy.Required, PaymentExpirySeatPolicy.ReleaseOnExpiry)
            .HandleAsync(Message(orderId: retryRef), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private OutboxMessage Message(string? orderId = null) =>
        OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentExpired",
            JsonSerializer.Serialize(new PaymentExpired(
                _tenant, PaymentId.New(), orderId ?? BookingPaymentOrderId.For(_bookingId), DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private Booking ConfirmedBooking()
    {
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var booking = Booking.Create(
            _tenant, new BookingClientId(_clientId), new BookingSlotId(_slotId),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStartUtc: start, nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false);
        return booking;
    }

    private ReleaseSeatOnPaymentExpiryHandler Handler(
        IBookingRepository bookings, PaymentTimingPolicy timing, PaymentExpirySeatPolicy seatPolicy)
    {
        var policies = Substitute.For<ITenantPaymentPolicyRepository>();
        policies.FindByTenantAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(TenantPaymentPolicy.Create(_tenant, timing, DateTimeOffset.UtcNow, seatPolicy));

        var start = DateTimeOffset.UtcNow.AddDays(1);
        var slot = FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlot.Create(
            _tenant, "Ранкова практика",
            new FlowOS.Modules.Scheduling.Domain.ValueObjects.TimeRange(start, start.AddHours(1)),
            10, "Hatha", FlowOS.Modules.Scheduling.Domain.ValueObjects.HallId.New(), priceKopecks: 25000);
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetByIdsAsync(_tenant, Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns([slot]);

        return new ReleaseSeatOnPaymentExpiryHandler(
            new GetPaymentTimingPolicyQueryHandler(policies),
            new GetPaymentExpirySeatPolicyQueryHandler(policies),
            bookings,
            new GetSlotsByIdsQueryHandler(slots),
            new CancelBookingHandler(bookings),
            NullLogger<ReleaseSeatOnPaymentExpiryHandler>.Instance);
    }

    private static IBookingRepository BookingRepository(Booking booking)
    {
        var repo = Substitute.For<IBookingRepository>();
        repo.FindAsync(Arg.Any<BookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(booking);
        return repo;
    }
}
