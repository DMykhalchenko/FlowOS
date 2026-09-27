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

    private sealed class Harness
    {
        private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
        private readonly DateTimeOffset _start = DateTimeOffset.UtcNow.AddHours(2);

        public TenantId Tenant { get; } = TenantId.New();
        public Guid SlotId { get; }
        public IOrderRepository Orders { get; } = Substitute.For<IOrderRepository>();
        public WalkInPaymentClient Client { get; }

        public Harness(bool isHost)
        {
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
                services.GetRequiredService<IServiceScopeFactory>(), Substitute.For<IAttendanceAdminClient>(), TimeProvider.System,
                NullLogger<WalkInPaymentClient>.Instance);
        }

        public Booking ConfirmedBooking(Guid slotId, Guid? membershipId = null) => Booking(slotId, confirm: true, membershipId);

        public Booking Booking(Guid slotId, bool confirm, Guid? membershipId = null)
        {
            var booking = FlowOS.Modules.Booking.Domain.Entities.Booking.Create(
                Tenant, new BookingClientId(Guid.NewGuid()), new BookingSlotId(slotId), tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, _start, DateTimeOffset.UtcNow, membershipId: membershipId);
            if (confirm)
                booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false);
            _bookings.FindAsync(booking.Id, Tenant, Arg.Any<CancellationToken>()).Returns(booking);
            return booking;
        }
    }
}
