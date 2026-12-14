// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.DeveloperPlatform;
using NSubstitute;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Component;

public sealed class RentedHallClassFilterTests
{
    private static readonly TenantId Hall = new(Guid.NewGuid());
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 18, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot Slot(SlotOwner owner) => ScheduleSlot.CreateHistoricalFixture(
        Hall, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New(), ownedBy: owner);

    private static string Payload(string name, Guid id) => "{\"" + name + "\":{\"Value\":\"" + id + "\"}}";

    private static Task<bool> IsHidden(
        SlotOwner? owner, string name = "SlotId", BookingAggregate? booking = null, Guid? classOfOccurrence = null)
    {
        var slot = owner is { } o ? Slot(o) : null;
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(slot);
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindAsync(Arg.Any<BookingId>(), Hall, Arg.Any<CancellationToken>()).Returns(booking);
        var id = Guid.NewGuid();
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindSlotsOfAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(classOfOccurrence is { } slotOf ? new Dictionary<Guid, Guid> { [id] = slotOf } : []);

        return new RentedHallClassFilter(slots, bookings, occurrences)
            .IsHiddenAsync(Hall, Payload(name, id), CancellationToken.None);
    }

    private static SlotOwner Teacher() => SlotOwner.Practitioner(PlatformActorId.New());

    private static BookingAggregate Booking() => BookingAggregate.CreateForActorOnTenantSlot(
        PlatformActorId.New(), Hall, new SlotId(Guid.NewGuid()), slotOwnerIsPractitioner: true,
        bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, Start, Start.AddDays(-1));

    [Theory]
    [InlineData("SlotId")]
    [InlineData("FirstSlotId")]
    public async Task ATeachersClassInAHall_IsHidden(string name) => Assert.True(await IsHidden(Teacher(), name));

    [Fact]
    public async Task TheStudiosOwnClass_IsSent() => Assert.False(await IsHidden(SlotOwner.Studio(Hall)));

    [Fact]
    public async Task AnUnreadableClass_IsHidden() => Assert.True(await IsHidden(null));

    [Fact]
    public async Task ABookingOnATeachersClass_IsHidden() =>
        Assert.True(await IsHidden(Teacher(), "BookingId", Booking()));

    [Fact]
    public async Task ABookingOnAStudiosClass_IsSent() =>
        Assert.False(await IsHidden(SlotOwner.Studio(Hall), "BookingId", Booking()));

    [Fact]
    public async Task APresenceAtATeachersClass_IsHidden() =>
        Assert.True(await IsHidden(Teacher(), "OccurrenceId", classOfOccurrence: Guid.NewGuid()));

    [Fact]
    public async Task APresenceAtAStudiosClass_IsSent() =>
        Assert.False(await IsHidden(SlotOwner.Studio(Hall), "OccurrenceId", classOfOccurrence: Guid.NewGuid()));

    [Fact]
    public async Task APresenceAtAnUnknownOccurrence_IsHidden() =>
        Assert.True(await IsHidden(SlotOwner.Studio(Hall), "OccurrenceId"));

    [Fact]
    public async Task AnEventWithoutAClass_IsSent() => Assert.False(await IsHidden(null, "HallId"));
}
