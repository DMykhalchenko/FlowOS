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
    // Fixed for the class rather than per-instance: [MemberData] is static and builds its payloads before
    // any test instance exists, so the ids it serializes must be the ones the handler under test resolves.
    // Fixed, not random: theory data is built in the discovery process and run in another one (xUnit v3, #11846).
    private static readonly TenantId SharedTenant = new(Guid.Parse("aa75762d-4438-42f6-aa1f-1b3b00000001"));
    private static readonly Guid SharedBookingId = Guid.Parse("aa75762d-4438-42f6-aa1f-1b3b00000002");

    private readonly TenantId _tenant = SharedTenant;
    private readonly Guid _bookingId = SharedBookingId;
    private readonly Guid _slotId = Guid.NewGuid();
    private readonly Guid _clientId = Guid.NewGuid();

    private const long OrderKopecks = 25000;

    private readonly IPractitionerPaymentPolicyRepository _teacherPolicies = Substitute.For<IPractitionerPaymentPolicyRepository>();
    private SlotOwner? _slotOwner;

    private GetPractitionerPaymentPolicyQueryHandler TeacherPolicy() => new(_teacherPolicies);

    private readonly Order _order;

    public ReleaseSeatOnPaymentExpiryHandlerTests() =>
        _order = Order.Create(
            SharedTenant, ConnectionOwner.Studio(SharedTenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), BookingPaymentOrderId.For(SharedBookingId),
            OrderKopecks, "Ранкова практика", DateTimeOffset.UtcNow);

    [Fact]
    public async Task RequiredPolicy_ReleaseOnExpiry_CancelsTheBooking()
    {
        var booking = ConfirmedBooking();
        var bookings = BookingRepository(booking);

        await Handler(bookings, PaymentTimingPolicy.Required)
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

        await Handler(bookings, timing)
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

        await Handler(bookings, PaymentTimingPolicy.Required)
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

        await Handler(bookings, PaymentTimingPolicy.Required)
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

        await Handler(bookings, PaymentTimingPolicy.Required)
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

        await Handler(bookings, PaymentTimingPolicy.Required)
            .HandleAsync(Message(orderId: retryRef), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #3832 — the three REFUSAL endings. Each raises its own event, none of which had a subscriber on the
    // booking side, and none of which the expiry timer can reach: Payment.Expire() requires Pending, so a
    // Failed row never becomes Expired and its seat was held against class capacity forever.
    //
    // The payload is the REAL event serialized, per this file's own rule, so a rename or a re-shaped value
    // object breaks the test before it breaks the live drain.
    [Theory]
    [MemberData(nameof(RefusalEvents))]
    public async Task TheGraceAfterARefusal_ReleasesTheSeat(string eventType, string payload)
    {
        var booking = ConfirmedBooking();
        var bookings = BookingRepository(booking);

        await AbandonmentHandler(eventType, bookings, PaymentTimingPolicy.Required)
            .HandleAsync(OutboxMessage.For(_tenant, eventType, payload, DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal("payment_failed", booking.CancellationReasonCode);
        await bookings.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The tenant gate is the point of #3639 and must hold on the refusal paths exactly as it does on the
    // timeout: under Off/Optional an unpaid booking is a legal state, so a declined CARD is still just "not
    // paying online" and must never cost the seat.
    [Theory]
    [MemberData(nameof(RefusalEvents))]
    public async Task TheGraceAfterARefusal_UnderOptionalTiming_NeverCancels(string eventType, string payload)
    {
        var bookings = BookingRepository(ConfirmedBooking());

        await AbandonmentHandler(eventType, bookings, PaymentTimingPolicy.Optional)
            .HandleAsync(OutboxMessage.For(_tenant, eventType, payload, DateTimeOffset.UtcNow), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // A refusal on a RETRY attempt carries the ":retry:<hex>" ref (#3655/#3819) — the second card being
    // declined is if anything more ordinary than the first. Parsing the raw tail as a Guid would read it as
    // "not mine" and hold the seat silently, which is the defect #3819 fixed on the expiry path.
    [Fact]
    public async Task AGraceLapseOnARetryAttempt_StillReleasesTheSeat()
    {
        var booking = ConfirmedBooking();
        var bookings = BookingRepository(booking);
        var retryRef = LiqPayAttemptReference.NewRetryRef(BookingPaymentOrderId.For(_bookingId));
        const string eventType = "FlowOS.Modules.Payments.Domain.Events.PaymentAbandonmentLapsed";
        var payload = JsonSerializer.Serialize(new PaymentAbandonmentLapsed(
            _tenant, PaymentId.New(), retryRef, DateTimeOffset.UtcNow, PaymentProvider.LiqPay));

        await AbandonmentHandler(eventType, bookings, PaymentTimingPolicy.Required)
            .HandleAsync(OutboxMessage.For(_tenant, eventType, payload, DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        await bookings.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The control for the theories above: a MEMBERSHIP payment being refused must still read as "not mine",
    // or the fix would pass by making the parser merely permissive — the worse bug, since this handler
    // cancels a booking and would then release a stranger's seat.
    [Fact]
    public async Task AGraceLapseOnAMembershipPayment_IsStillNotMine()
    {
        var bookings = BookingRepository(ConfirmedBooking());
        const string eventType = "FlowOS.Modules.Payments.Domain.Events.PaymentAbandonmentLapsed";
        var payload = JsonSerializer.Serialize(new PaymentAbandonmentLapsed(
            _tenant, PaymentId.New(), MembershipPurchaseOrderId.For(Guid.NewGuid()), DateTimeOffset.UtcNow,
            PaymentProvider.LiqPay));

        await AbandonmentHandler(eventType, bookings, PaymentTimingPolicy.Required)
            .HandleAsync(OutboxMessage.For(_tenant, eventType, payload, DateTimeOffset.UtcNow), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The seat answers to the ORDER, not to one attempt. A Required tenant whose student was declined
    // online and then paid AT THE DESK has a settled order and a live Failed row; without this gate the
    // Failed row cancels the paid booking, and PaymentRefundOwedOnBookingCancellationHandler goes on to
    // stamp RefundOwed on cash the studio legitimately holds.
    [Fact]
    public async Task AGraceLapse_OnAnOrderSettledInCash_LeavesTheSeatAlone()
    {
        var bookings = BookingRepository(ConfirmedBooking());
        const string eventType = "FlowOS.Modules.Payments.Domain.Events.PaymentAbandonmentLapsed";
        var payload = JsonSerializer.Serialize(new PaymentAbandonmentLapsed(
            _tenant, PaymentId.New(), BookingPaymentOrderId.For(_bookingId), DateTimeOffset.UtcNow,
            PaymentProvider.LiqPay));

        var cash = Payment.Create(_tenant, _order.Id, PaymentClientId.ForCrmClient(_clientId),
            "desk-" + Guid.NewGuid(), OrderKopecks, "Ранкова практика", SettlementKind.Cash);
        cash.MarkCompleted("{}", DateTimeOffset.UtcNow);

        await AbandonmentHandler(eventType, bookings, PaymentTimingPolicy.Required, cash)
            .HandleAsync(OutboxMessage.For(_tenant, eventType, payload, DateTimeOffset.UtcNow), CancellationToken.None);

        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // The drain window is not instant (OutboxDrainWorker polls), so "declined, pressed pay again" routinely
    // means a Pending sibling exists when this event drains. Order.Void succeeds against a merely-Pending
    // row, so without this gate the retry's later success lands on a voided order: charged, cancelled,
    // refund owed. The seat belongs to the live attempt until IT ends — and then its own event returns here.
    [Fact]
    public async Task AGraceLapse_WithARetryStillPending_LeavesTheSeatAlone()
    {
        var bookings = BookingRepository(ConfirmedBooking());
        const string eventType = "FlowOS.Modules.Payments.Domain.Events.PaymentAbandonmentLapsed";
        var payload = JsonSerializer.Serialize(new PaymentAbandonmentLapsed(
            _tenant, PaymentId.New(), BookingPaymentOrderId.For(_bookingId), DateTimeOffset.UtcNow,
            PaymentProvider.LiqPay));

        var retry = Payment.Create(_tenant, _order.Id, PaymentClientId.ForCrmClient(_clientId),
            LiqPayAttemptReference.NewRetryRef(BookingPaymentOrderId.For(_bookingId)), OrderKopecks,
            "Ранкова практика", provider: PaymentProvider.LiqPay);

        await AbandonmentHandler(eventType, bookings, PaymentTimingPolicy.Required, retry)
            .HandleAsync(OutboxMessage.For(_tenant, eventType, payload, DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Equal(PaymentStatus.Pending, retry.Status);
        await bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    public static TheoryData<string, string> RefusalEvents()
    {
        // One route, not three: the ruling routes every refusal — LiqPay, Monobank, POS — through the same
        // grace sweep, which raises one event whatever refused. The three refusal events are asserted to be
        // UNSUBSCRIBED by SeatReleaseCoversEveryAbandonmentEventTests; here we exercise what does release.
        return new TheoryData<string, string>
        {
            {
                "FlowOS.Modules.Payments.Domain.Events.PaymentAbandonmentLapsed",
                JsonSerializer.Serialize(new PaymentAbandonmentLapsed(
                    SharedTenant, PaymentId.New(), BookingPaymentOrderId.For(SharedBookingId), DateTimeOffset.UtcNow,
                    PaymentProvider.LiqPay))
            },
        };
    }

    private OutboxMessage Message(string? orderId = null) =>
        OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentExpired",
            JsonSerializer.Serialize(new PaymentExpired(
                _tenant, PaymentId.New(), orderId ?? BookingPaymentOrderId.For(_bookingId), DateTimeOffset.UtcNow,
                PaymentProvider.LiqPay, SettlementKind.Charge)),
            DateTimeOffset.UtcNow);

    private Booking ConfirmedBooking()
    {
        var now = DateTimeOffset.UtcNow;
        var start = now.AddDays(1);
        var booking = Booking.Create(
            _tenant, new BookingClientId(_clientId), new BookingSlotId(_slotId),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: start, nowUtc: now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, now);
        return booking;
    }

    /// <summary>
    /// The subclass that actually subscribes <paramref name="eventType"/>, resolved the way the drainer
    /// does — by event type — rather than by naming one handler and trusting it is the right one. A test
    /// that constructed the handler directly would pass even if Program.cs pointed that event elsewhere.
    /// </summary>
    private SeatReleaseOnPaymentAbandonmentHandler AbandonmentHandler(
        string eventType, IBookingRepository bookings, PaymentTimingPolicy timing,
        params Payment[] attempts)
    {
        var (timingHandler, slots, cancel) = Dependencies(bookings, timing);
        var (orders, payments) = MoneySide(attempts);

        SeatReleaseOnPaymentAbandonmentHandler handler = eventType switch
        {
            "FlowOS.Modules.Payments.Domain.Events.PaymentExpired" =>
                new ReleaseSeatOnPaymentExpiryHandler(timingHandler, TeacherPolicy(), bookings, slots, cancel, orders, payments,
                    NullLogger<ReleaseSeatOnPaymentExpiryHandler>.Instance),
            "FlowOS.Modules.Payments.Domain.Events.PaymentAbandonmentLapsed" =>
                new ReleaseSeatOnAbandonmentLapseHandler(timingHandler, TeacherPolicy(), bookings, slots, cancel, orders, payments,
                    NullLogger<ReleaseSeatOnAbandonmentLapseHandler>.Instance),
            _ => throw new InvalidOperationException($"test.no_seat_release_handler_for_{eventType}"),
        };

        Assert.Equal(eventType, handler.EventType);
        return handler;
    }

    private ReleaseSeatOnPaymentExpiryHandler Handler(
        IBookingRepository bookings, PaymentTimingPolicy timing)
    {
        var (timingHandler, slots, cancel) = Dependencies(bookings, timing);

        var (orders, payments) = MoneySide();

        return new ReleaseSeatOnPaymentExpiryHandler(
            timingHandler, TeacherPolicy(), bookings, slots, cancel, orders, payments,
            NullLogger<ReleaseSeatOnPaymentExpiryHandler>.Instance);
    }

    private (GetPaymentTimingPolicyQueryHandler, GetSlotsByIdsQueryHandler, CancelBookingHandler) Dependencies(
        IBookingRepository bookings, PaymentTimingPolicy timing)
    {
        var policies = Substitute.For<ITenantPaymentPolicyRepository>();
        policies.FindByTenantAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(TenantPaymentPolicy.Create(_tenant, timing, DateTimeOffset.UtcNow));

        var start = DateTimeOffset.UtcNow.AddDays(1);
        var slot = FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlot.Create(
            _tenant, "Ранкова практика",
            new FlowOS.Modules.Scheduling.Domain.ValueObjects.TimeRange(start, start.AddHours(1)),
            10, "Hatha", FlowOS.Modules.Scheduling.Domain.ValueObjects.HallId.New(), priceKopecks: 25000, ownedBy: _slotOwner);
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetByIdsAsync(_tenant, Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns([slot]);

        return (
            new GetPaymentTimingPolicyQueryHandler(policies),
            new GetSlotsByIdsQueryHandler(slots),
            new CancelBookingHandler(bookings));
    }

    /// <summary>
    /// The order this booking's money hangs on, plus whatever attempts have been made against it. The
    /// default — an order owing its full price, no attempts — is the state every seat-release case other
    /// than the two money-gate ones is in.
    /// </summary>
    private (IOrderRepository, IPaymentRepository) MoneySide(params Payment[] attempts)
    {
        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(_tenant, BookingPaymentOrderId.For(_bookingId), Arg.Any<CancellationToken>())
            .Returns(_order);

        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByOrderAsync(_order.Id, _tenant, Arg.Any<CancellationToken>())
            .Returns(attempts);

        return (orders, payments);
    }

    [Theory]
    [InlineData(PaymentTimingPolicy.Required, PaymentTimingPolicy.Off, true)]
    [InlineData(PaymentTimingPolicy.Optional, PaymentTimingPolicy.Required, false)]
    [InlineData(null, PaymentTimingPolicy.Required, true)]
    [InlineData(null, PaymentTimingPolicy.Optional, false)]
    public async Task ATeachersClass_TakesTheTeachersTimingFirstAndTheHallsWhenNoneIsSet(
        PaymentTimingPolicy? teachers, PaymentTimingPolicy halls, bool cancels)
    {
        var teacher = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        _slotOwner = SlotOwner.Practitioner(teacher);
        var anchor = new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
        var own = PractitionerPaymentPolicy.Create(teacher, anchor);
        own.Set(teachers, null, anchor);
        _teacherPolicies.FindByActorAsync(teacher, Arg.Any<CancellationToken>()).Returns(own);

        var booking = ConfirmedBooking();
        var bookings = BookingRepository(booking);

        await Handler(bookings, halls).HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(cancels ? BookingStatus.Cancelled : BookingStatus.Confirmed, booking.Status);
    }

    private static IBookingRepository BookingRepository(Booking booking)
    {
        var repo = Substitute.For<IBookingRepository>();
        repo.FindAsync(Arg.Any<BookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(booking);
        return repo;
    }
}
