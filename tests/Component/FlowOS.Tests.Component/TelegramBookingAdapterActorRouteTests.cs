// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Booking;
using FlowOS.Web.Telegram;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Component;

// #7480 — the Telegram door asks the slot's OWNER: a practitioner's class in a studio's hall is booked as the student's actor under the
// hall's tenant, and no CRM client is resolved for the studio. The adapter is built with null for every studio-route dependency, so a
// booking that reached the Client route would fail on one of them instead of being stored.
public sealed class TelegramBookingAdapterActorRouteTests
{
    private static readonly TenantId Hall = TenantId.New();
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2030, 1, 5, 9, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public async Task APractitionersClassInAHall_IsBookedAsTheActor_WithNoStudioClient()
    {
        var stored = new List<BookingAggregate>();
        var bookings = Substitute.For<IBookingRepository>();
        bookings.ExecuteUnderSlotCapacityLockAsync(
                Arg.Any<SlotId>(), Arg.Any<Func<CancellationToken, Task<VenuelessBookingDto>>>(), Arg.Any<CancellationToken>())
            .Returns(ci => ci.Arg<Func<CancellationToken, Task<VenuelessBookingDto>>>()(ci.Arg<CancellationToken>()));
        bookings.HasActiveBookingForSlotByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<SlotId>(), Arg.Any<CancellationToken>())
            .Returns(false);
        bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<SlotId, int>>(new Dictionary<SlotId, int>()));
        bookings.AddAsync(Arg.Do<BookingAggregate>(stored.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var slot = ScheduleSlot.CreateHistoricalFixture(
            Hall, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New(),
            ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));
        slot.OpenBooking(nowUtc: new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(slot);

        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.BookingRouteByOwner).Returns(true);

        var adapter = new TelegramBookingAdapter(
            createBooking: null!, cancelBooking: null!, getClientBookings: null!, bookingRepository: bookings, slotRepository: slots,
            clients: null!, resolveClient: null!,
            isSlotInstructor: new IsActorSlotInstructorHandler(slots, Substitute.For<IStudioInstructorRepository>()),
            users: null!, students: null!, practitioners: null!, usableMembership: null!, tenantStatus: null!, checkout: null!,
            configuration: null!,
            actorBooker: new ActorSlotBooker(
                new CreateVenuelessBookingHandler(bookings, new FixedClock()),
                new CreateBookingForActorOnTenantSlotHandler(bookings, new FixedClock()),
                flags),
            trials: null!,
            waitlist: null!,
            acceptPromotion: null!,
            clock: TimeProvider.System);
        var actor = PlatformActorId.New();

        var result = await adapter.RequestBookingAsync(Hall, actor, slot.Id.Value, CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.Confirmed, result.Outcome);
        var booking = Assert.Single(stored);
        Assert.Equal(BookingSubjectKind.PlatformActor, booking.SubjectKind);
        Assert.Equal(actor.Value, booking.SubjectId);
        Assert.Equal(Hall, booking.TenantIdOrNull);
    }
}
