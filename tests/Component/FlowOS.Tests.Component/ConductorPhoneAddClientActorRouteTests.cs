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
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Component;

// #7480 — the conductor adds a person by phone to a practitioner's class in a studio's hall: the person is booked as the class's student
// by the practitioner's route, under the hall's tenant, and no studio CRM client is resolved (none of the client services is registered, so
// reaching the studio route would throw).
public sealed class ConductorPhoneAddClientActorRouteTests
{
    private static readonly TenantId Hall = TenantId.New();
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2030, 1, 5, 9, 0, 0, TimeSpan.Zero);
    }

    private static (IServiceProvider Services, List<BookingAggregate> Stored, ScheduleSlot Slot) Build(bool flagOn, ScheduleSlot slot)
    {
        var stored = new List<BookingAggregate>();
        var bookings = Substitute.For<IBookingRepository>();
        bookings.ExecuteUnderSlotCapacityLockAsync(
                Arg.Any<SlotId>(), Arg.Any<Func<CancellationToken, Task<VenuelessBookingDto>>>(), Arg.Any<CancellationToken>())
            .Returns(ci => ci.Arg<Func<CancellationToken, Task<VenuelessBookingDto>>>()(ci.Arg<CancellationToken>()));
        bookings.HasActiveBookingForSlotByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<SlotId>(), Arg.Any<CancellationToken>()).Returns(false);
        bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<SlotId, int>>(new Dictionary<SlotId, int>()));
        bookings.AddAsync(Arg.Do<BookingAggregate>(stored.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(slot);
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.BookingRouteByOwner).Returns(flagOn);

        var services = new ServiceCollection()
            .AddSingleton(slots)
            .AddSingleton(bookings)
            .AddSingleton(new ActorSlotBooker(
                new CreateVenuelessBookingHandler(bookings, new FixedClock()),
                new CreateBookingForActorOnTenantSlotHandler(bookings, new FixedClock()),
                flags))
            .BuildServiceProvider();
        return (services, stored, slot);
    }

    private static ScheduleSlot HallClass(SlotOwner owner)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(
            Hall, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New(), ownedBy: owner);
        slot.OpenBooking(nowUtc: new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));
        return slot;
    }

    private static EventDetailDto Detail(ScheduleSlot slot) => new(
        slot.Id.Value, slot.Title, Start, Start.AddHours(1), Hall.Value, slot.Owner, string.Empty, null, 10, "BookingOpen", null);

    [Fact]
    public async Task APractitionersClassInTheHall_IsBookedForThePersonAsTheirActor_NoStudioClient()
    {
        var (services, stored, slot) = Build(flagOn: true, HallClass(SlotOwner.Practitioner(PlatformActorId.New())));
        var person = PlatformActorId.New();

        var result = await ConductorPhoneAddClient.TryAttachOnActorRouteAsync(
            services, Hall, Detail(slot), person, "Олена", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(PhoneAddConfirmKind.Added, result!.Kind);
        Assert.True(result.AsBooking);
        var booking = Assert.Single(stored);
        Assert.Equal(BookingSubjectKind.PlatformActor, booking.SubjectKind);
        Assert.Equal(person.Value, booking.SubjectId);
        Assert.Equal(Hall, booking.TenantIdOrNull);
        Assert.Equal(booking.Id.Value, result.BookingId);
    }

    [Fact]
    public async Task AStudiosOwnClass_IsLeftToTheStudioRoute()
    {
        var (services, stored, slot) = Build(flagOn: true, HallClass(SlotOwner.Studio(Hall)));

        var result = await ConductorPhoneAddClient.TryAttachOnActorRouteAsync(
            services, Hall, Detail(slot), PlatformActorId.New(), "Олена", CancellationToken.None);

        Assert.Null(result);
        Assert.Empty(stored);
    }

    [Fact]
    public async Task APractitionersClassInTheHall_WithTheFlagOff_IsLeftToTheStudioRoute()
    {
        var (services, stored, slot) = Build(flagOn: false, HallClass(SlotOwner.Practitioner(PlatformActorId.New())));

        var result = await ConductorPhoneAddClient.TryAttachOnActorRouteAsync(
            services, Hall, Detail(slot), PlatformActorId.New(), "Олена", CancellationToken.None);

        Assert.Null(result);
        Assert.Empty(stored);
    }
}
