// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using Booking = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #6397 — phase 3 for a booking made by phone before the start, on the REAL client: who may ask, and which booking.
// Each refusal is asserted by what did NOT happen — no order read, none written — not by the code alone.
public sealed class WalkInPaymentClientBookingTests
{
    [Fact]
    public async Task BeforeTheStart_SomeoneWhoIsNeitherHostNorTeacher_IsRefused_AndNoOrderIsTouched()
    {
        var h = new Harness(isHost: false);
        var booking = h.ConfirmedBooking(h.SlotId);

        var state = await h.Client.RequestAsync(h.SlotId, ClassPaymentSubject.Booking(booking.Id.Value), PlatformActorId.New(), CancellationToken.None);

        Assert.Equal("act.not_conductor", state.ErrorCode);
        await h.Orders.DidNotReceive().FindBySubjectRefAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // Control for the refusal above: the same booking, asked by a Host, passes the gate and reaches the order question.
    [Fact]
    public async Task ABookingOnAnotherClass_IsRefused_EvenToAHost()
    {
        var h = new Harness(isHost: true);
        var elsewhere = h.ConfirmedBooking(Guid.NewGuid());

        var state = await h.Client.RequestAsync(h.SlotId, ClassPaymentSubject.Booking(elsewhere.Id.Value), PlatformActorId.New(), CancellationToken.None);

        Assert.Equal("booking.not_found", state.ErrorCode);
        await h.Orders.DidNotReceive().FindBySubjectRefAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ABookingNotYetConfirmed_IsRefused()
    {
        var h = new Harness(isHost: true);
        var requested = h.Booking(h.SlotId, confirm: false);

        var state = await h.Client.RequestAsync(h.SlotId, ClassPaymentSubject.Booking(requested.Id.Value), PlatformActorId.New(), CancellationToken.None);

        Assert.Equal("booking.not_found", state.ErrorCode);
    }

    // What the booking recorded covers it (#3106): no amount, and no order minted by this step.
    [Fact]
    public async Task ABookingMadeAgainstAMembership_IsCovered_AndMintsNoOrder()
    {
        var h = new Harness(isHost: true);
        var booking = h.ConfirmedBooking(h.SlotId, membershipId: Guid.NewGuid());

        var state = await h.Client.RequestAsync(h.SlotId, ClassPaymentSubject.Booking(booking.Id.Value), PlatformActorId.New(), CancellationToken.None);

        Assert.Equal(WalkInPaymentKind.Covered, state.Kind);
        await h.Orders.Received().FindBySubjectRefAsync(h.Tenant, $"booking-{booking.Id.Value}", Arg.Any<CancellationToken>());
        await h.Orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }

    // A Host who added someone a minute before the start still takes their payment after it: payment is not a roster
    // edit, so the add door's before/after split does not apply here.
    [Fact]
    public async Task AfterTheStart_AHostWhoDoesNotConduct_StillTakesTheBookingsPayment()
    {
        var h = new Harness(isHost: true, startsIn: TimeSpan.FromMinutes(-5));
        var booking = h.ConfirmedBooking(h.SlotId, membershipId: Guid.NewGuid());

        var state = await h.Client.RequestAsync(h.SlotId, ClassPaymentSubject.Booking(booking.Id.Value), PlatformActorId.New(), CancellationToken.None);

        Assert.Equal(WalkInPaymentKind.Covered, state.Kind);
    }

    // The booking's order has one writer — the outbox. When it has not drained, the step waits and then says so; it
    // never provisions a second order that could race the drain into two.
    [Fact]
    public async Task WhenTheOutboxHasNotWrittenTheOrder_TheStepWaits_ThenSaysSo_AndWritesNoOrder()
    {
        var h = new Harness(isHost: true);
        var booking = h.ConfirmedBooking(h.SlotId);

        var state = await h.Client.RequestAsync(h.SlotId, ClassPaymentSubject.Booking(booking.Id.Value), PlatformActorId.New(), CancellationToken.None);

        Assert.Equal("walk_in_pay.order_pending", state.ErrorCode);
        await h.Orders.Received(21).FindBySubjectRefAsync(h.Tenant, $"booking-{booking.Id.Value}", Arg.Any<CancellationToken>());
        await h.Orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }

    private sealed class Harness
    {
        private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
        private readonly DateTimeOffset _start;

        public TenantId Tenant { get; } = TenantId.New();
        public Guid SlotId { get; }
        public IOrderRepository Orders { get; } = Substitute.For<IOrderRepository>();
        public WalkInPaymentClient Client { get; }

        public Harness(bool isHost, TimeSpan? startsIn = null)
        {
            _start = DateTimeOffset.UtcNow + (startsIn ?? TimeSpan.FromHours(2));
            var slot = ScheduleSlot.CreateHistoricalFixture(
                Tenant, "Вечірня Виньяса", new TimeRange(_start, _start.AddHours(1)), 10, "Vinyasa", HallId.New(), priceKopecks: 25000);
            SlotId = slot.Id.Value;

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
                .Returns((IReadOnlyList<StudioInstructor>)[]);
            var hosts = Substitute.For<ITenantHostResolver>();
            hosts.IsHostOfTenantAsync(Arg.Any<TenantId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(isHost);

            var services = new ServiceCollection()
                .AddSingleton(slots)
                .AddSingleton(instructors)
                .AddSingleton(Substitute.For<IHallRepository>())
                .AddScoped<GetEventDetailHandler>()
                .AddSingleton(hosts)
                .AddSingleton(_bookings)
                .AddSingleton(Orders)
                .BuildServiceProvider();

            Client = new WalkInPaymentClient(
                services.GetRequiredService<IServiceScopeFactory>(), Substitute.For<IAttendanceAdminClient>(), new ImmediateTimeProvider(),
                NullLogger<WalkInPaymentClient>.Instance);
        }

        public Booking ConfirmedBooking(Guid slotId, Guid? membershipId = null) => Booking(slotId, confirm: true, membershipId);

        public Booking Booking(Guid slotId, bool confirm, Guid? membershipId = null)
        {
            var booking = FlowOS.Modules.Booking.Domain.Entities.Booking.Create(
                Tenant, new BookingClientId(Guid.NewGuid()), new BookingSlotId(slotId), tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, _start, _start.AddHours(-1), membershipId: membershipId);
            if (confirm)
                booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
            _bookings.FindAsync(booking.Id, Tenant, Arg.Any<CancellationToken>()).Returns(booking);
            return booking;
        }
    }

    // Every delay elapses at once, so the bounded wait for the outbox runs its polls without real time passing.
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
