// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using Booking = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using IActOccurrenceRepository = FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository;
using IBookingRepository = FlowOS.Modules.Booking.Application.Queries.IBookingRepository;

namespace FlowOS.Tests.Component;

// #7328 / DEC-211 — «a payment is always bound to a booking», on the REAL payment client. A walk-in the conductor admitted is
// a presence part AND a confirmed booking; the roster's «Оплата» keys by the part, and the client must charge the BOOKING's
// order. Each case is asserted by which order was asked for and which was never touched, not by a status word.
public sealed class WalkInPaymentClientWalkInWithBookingTests
{
    [Fact]
    public async Task AWalkInWhoHoldsABooking_IsChargedOnTheBookingsOrder_AndTheParts_IsNeverTouched()
    {
        var h = new Harness(withBooking: true);

        var state = await h.Client.RequestAsync(h.SlotId, ClassPaymentSubject.WalkIn(h.PartId), h.Conductor, CancellationToken.None);

        Assert.Equal("walk_in_pay.order_pending", state.ErrorCode);
        await h.Orders.Received().FindBySubjectRefAsync(h.Tenant, BookingPaymentOrderId.For(h.BookingId), Arg.Any<CancellationToken>());
        await h.Orders.DidNotReceive().FindBySubjectRefAsync(h.Tenant, WalkInPaymentOrderId.For(h.PartId), Arg.Any<CancellationToken>());
        await h.Orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }

    // #14053 (DEC-458) — the class is a teacher's; a Host of the studio who asks the walk-in to pay stamps the request on the part.
    [Fact]
    public async Task AStudioHost_AsksAWalkInToPay_OnATeachersClass()
    {
        var h = new Harness(withBooking: false, ledByAnother: true);

        // The order itself is minted past the stamp by services this harness does not wire.
        await Record.ExceptionAsync(() => h.Client.RequestAsync(h.SlotId, ClassPaymentSubject.WalkIn(h.PartId), h.Conductor, CancellationToken.None));

        Assert.NotNull(h.Occurrence.Parts.Single(part => part.Id.Value == h.PartId).OwnPaymentRequestedAt);
    }

    [Fact]
    public async Task AWalkInWithNoBooking_StillPaysByItsPart()
    {
        var h = new Harness(withBooking: false);

        // The part path goes on to read membership and stamp the request — services this harness does not wire. What is asserted
        // is the first thing it does, which is to ask for the PART's order.
        await Record.ExceptionAsync(() => h.Client.RequestAsync(h.SlotId, ClassPaymentSubject.WalkIn(h.PartId), h.Conductor, CancellationToken.None));

        await h.Orders.Received().FindBySubjectRefAsync(h.Tenant, WalkInPaymentOrderId.For(h.PartId), Arg.Any<CancellationToken>());
        await h.Orders.DidNotReceive().FindBySubjectRefAsync(h.Tenant, Arg.Is<string>(s => s.StartsWith("booking-")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACancelledBooking_IsNotTheWalkInsDebt_SoThePartKeepsItsOwnOrder()
    {
        var h = new Harness(withBooking: true, bookingCancelled: true);

        await Record.ExceptionAsync(() => h.Client.RequestAsync(h.SlotId, ClassPaymentSubject.WalkIn(h.PartId), h.Conductor, CancellationToken.None));

        await h.Orders.Received().FindBySubjectRefAsync(h.Tenant, WalkInPaymentOrderId.For(h.PartId), Arg.Any<CancellationToken>());
        await h.Orders.DidNotReceive().FindBySubjectRefAsync(h.Tenant, BookingPaymentOrderId.For(h.BookingId), Arg.Any<CancellationToken>());
    }

    // The roster's «Очікує оплату» / «Оплата» read the same fact keyed by the PART: what a walk-in owes is the booking's order.
    [Fact]
    public async Task TheRostersOwedRead_ForAWalkInWhoHoldsABooking_AsksTheBookingsOrder()
    {
        var h = new Harness(withBooking: true);

        await h.Client.GetRosterAsync(h.SlotId, [h.PartId], h.Conductor, CancellationToken.None);

        await h.Orders.Received().FindBySubjectRefAsync(h.Tenant, BookingPaymentOrderId.For(h.BookingId), Arg.Any<CancellationToken>());
        await h.Orders.DidNotReceive().FindBySubjectRefAsync(h.Tenant, WalkInPaymentOrderId.For(h.PartId), Arg.Any<CancellationToken>());
    }

    // #7480 — a practitioner's class in a rented hall is booked by the person's own actor: the match must find that booking, or the
    // person would owe a second order beside the booking's.
    [Fact]
    public async Task TheRostersOwedRead_ForAWalkInWhoHoldsARentedHallBooking_AsksTheBookingsOrder()
    {
        var h = new Harness(withBooking: true, rentedActor: true);

        await h.Client.GetRosterAsync(h.SlotId, [h.PartId], h.Conductor, CancellationToken.None);

        await h.Orders.Received().FindBySubjectRefAsync(h.Tenant, BookingPaymentOrderId.For(h.BookingId), Arg.Any<CancellationToken>());
        await h.Orders.DidNotReceive().FindBySubjectRefAsync(h.Tenant, WalkInPaymentOrderId.For(h.PartId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheRostersOwedRead_ForAWalkInWithNoBooking_AsksThePartsOrder()
    {
        var h = new Harness(withBooking: false);

        await h.Client.GetRosterAsync(h.SlotId, [h.PartId], h.Conductor, CancellationToken.None);

        await h.Orders.Received().FindBySubjectRefAsync(h.Tenant, WalkInPaymentOrderId.For(h.PartId), Arg.Any<CancellationToken>());
    }

    private sealed class Harness
    {
        public TenantId Tenant { get; } = TenantId.New();
        public Guid SlotId { get; }
        public Guid PartId { get; }
        public ActOccurrence Occurrence { get; }
        public Guid BookingId { get; private set; }
        public PlatformActorId Conductor { get; } = PlatformActorId.New();
        public IOrderRepository Orders { get; } = Substitute.For<IOrderRepository>();
        public WalkInPaymentClient Client { get; }

        public Harness(bool withBooking, bool bookingCancelled = false, bool rentedActor = false, bool ledByAnother = false)
        {
            var start = DateTimeOffset.UtcNow.AddMinutes(-10);
            var slot = ScheduleSlot.CreateHistoricalFixture(
                Tenant, "Вечірня Виньяса", new TimeRange(start, start.AddHours(1)), 10, "Vinyasa", HallId.New(), priceKopecks: 25000);
            SlotId = slot.Id.Value;

            // The walk-in is DEC-057's surrogate: the part's subject IS the CRM client id, the same id the booking carries.
            var clientId = Guid.NewGuid();
            var host = TrustSubjectRef.From(Conductor);
            var occurrence = ActOccurrence.OpenOnSchedule(
                Tenant, new AttendanceSlotId(SlotId), host, start.AddHours(1), conductor: ledByAnother ? TrustSubjectRef.From(PlatformActorId.New()) : null);
            Occurrence = occurrence;
            var surrogate = rentedActor
                ? TrustSubjectRef.From(PlatformActorId.New())
                : TrustSubjectRef.From(Tenant, new AttendanceClientId(clientId));
            occurrence.RecordStudentPresent(surrogate, host, CommitKind.WalkIn, ledByAnother);
            PartId = occurrence.Parts.Single(p => p.Subject == surrogate).Id.Value;

            var bookings = Substitute.For<IBookingRepository>();
            var held = new List<Booking>();
            if (withBooking && rentedActor)
            {
                var rented = Booking.CreateForActorOnTenantSlot(
                    PlatformActorId.From(surrogate.Opaque), Tenant, new BookingSlotId(SlotId), slotOwnerIsPractitioner: true,
                    bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
                    slotStartUtc: new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.Zero),
                    nowUtc: new DateTimeOffset(2030, 1, 5, 10, 0, 0, TimeSpan.Zero));
                rented.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
                BookingId = rented.Id.Value;
                bookings.FindAsync(rented.Id, Tenant, Arg.Any<CancellationToken>()).Returns(rented);
                held.Add(rented);
            }
            else if (withBooking)
            {
                var now = DateTimeOffset.UtcNow;
                var booking = Booking.CreateForWalkIn(
                    Tenant, new BookingClientId(clientId), new BookingSlotId(SlotId), tenantSuspended: false, bookerIsSlotInstructor: false,
                    slotStatusIsBookingOpen: true, now);
                booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, now);
                if (bookingCancelled)
                    booking.CancelBecauseWalkInAdmissionFailed(now);
                BookingId = booking.Id.Value;
                bookings.FindAsync(booking.Id, Tenant, Arg.Any<CancellationToken>()).Returns(booking);
                held.Add(booking);
            }

            bookings.GetBySlotAsync(Tenant, new BookingSlotId(SlotId), Arg.Any<CancellationToken>()).Returns(held);

            var occurrences = Substitute.For<IActOccurrenceRepository>();
            occurrences.FindByPartAsync(new ParticipantPartId(PartId), Tenant, Arg.Any<CancellationToken>()).Returns(occurrence);

            var attendance = Substitute.For<IAttendanceAdminClient>();
            attendance.MayConductAsync(Tenant.Value, SlotId, Conductor.Value, Arg.Any<CancellationToken>()).Returns(true);
            attendance.ActsAsHostAsync(Tenant.Value, SlotId, Conductor.Value, Arg.Any<CancellationToken>()).Returns(ledByAnother);

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
                .Returns((IReadOnlyList<StudioInstructor>)[]);
            var hosts = Substitute.For<ITenantHostResolver>();
            hosts.IsHostOfTenantAsync(Arg.Any<TenantId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(true);

            var services = new ServiceCollection()
                .AddSingleton(slots)
                .AddSingleton(instructors)
                .AddSingleton(Substitute.For<IHallRepository>())
                .AddScoped<GetEventDetailHandler>()
                .AddSingleton(hosts)
                .AddSingleton(Substitute.For<FlowOS.Web.CRM.ICrmAdminClient>())
                .AddSingleton(bookings)
                .AddSingleton(occurrences)
                .AddSingleton(Substitute.For<IClientRepository>())
                .AddScoped<RecordOwnPaymentRequestedHandler>()
                .AddSingleton(Orders)
                .AddSingleton(Substitute.For<IPaymentRepository>())
                .AddScoped<GetPaymentStatusByOrderIdQueryHandler>()
                .BuildServiceProvider();

            Client = new WalkInPaymentClient(
                services.GetRequiredService<IServiceScopeFactory>(), attendance, new ImmediateTimeProvider(), NullLogger<WalkInPaymentClient>.Instance);
        }
    }

    // Every delay elapses at once, so the bounded wait for the booking's order runs its polls without real time passing.
    private sealed class ImmediateTimeProvider : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            callback(state);
            return new DoneTimer();
        }

        private sealed class DoneTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
