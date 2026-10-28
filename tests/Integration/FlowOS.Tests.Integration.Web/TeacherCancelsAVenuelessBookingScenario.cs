// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Web;

// #6311 — a teacher cancels a participant's booking on a class they run without a venue, on a real database.
// Two things only a real provider proves: the cancel of a TENANTLESS booking persists (SaveChanges runs the
// outbox interceptor over a BookingCancelled whose tenant is null), and a non-owner is refused with the
// booking left exactly as it was.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class TeacherCancelsAVenuelessBookingScenario
{
    private readonly ScenarioWorld _world;

    public TeacherCancelsAVenuelessBookingScenario(ScenarioWorld world) => _world = world;

    private ScheduleSlot ParkClass(PlatformActorId owner)
    {
        var start = _world.Clock.Now.AddDays(3);
        return ScheduleSlot.Create(null, "Йога у парку", new TimeRange(start, start.AddHours(1)), capacity: 10,
            discipline: "hatha-yoga", hallId: null, location: "Park", ownedBy: SlotOwner.Practitioner(owner));
    }

    private async Task<BookingAggregate> ABookingOnAsync(ScheduleSlot slot)
    {
        await using var db = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var booking = BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), new SlotId(slot.Id.Value),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: slot.ScheduledRange.StartUtc,
            nowUtc: _world.Clock.Now);
        var repository = new BookingRepository(db);
        await repository.AddAsync(booking, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
        return booking;
    }

    private async Task<BookingStatus> StatusOfAsync(BookingId id)
    {
        await using var db = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        return await db.Bookings.AsNoTracking().Where(b => b.Id == id).Select(b => b.Status).SingleAsync();
    }

    private async Task CancelAsync(BookingAggregate booking, ScheduleSlot slot, PlatformActorId acting, PlatformActorId? owner)
    {
        await using var db = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        await new CancelVenuelessBookingHandler(new BookingRepository(db)).HandleAsync(
            new CancelVenuelessBookingCommand(
                acting, booking.Id, booking.SlotId, owner, slot.ScheduledRange.StartUtc, TimeSpan.FromHours(4), "slot_owner_cancelled"),
            CancellationToken.None);
    }

    [Fact]
    public async Task TheSlotOwner_CancelsATenantlessBooking_AndItPersists()
    {
        var teacher = PlatformActorId.New();
        var slot = ParkClass(teacher);
        var booking = await ABookingOnAsync(slot);

        await CancelAsync(booking, slot, acting: teacher, owner: teacher);

        Assert.Equal(BookingStatus.Cancelled, await StatusOfAsync(booking.Id));
    }

    [Fact]
    public async Task ANonOwner_IsRefused_AndTheBookingIsUntouched()
    {
        var teacher = PlatformActorId.New();
        var slot = ParkClass(teacher);
        var booking = await ABookingOnAsync(slot);
        var before = await StatusOfAsync(booking.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CancelAsync(booking, slot, acting: PlatformActorId.New(), owner: teacher));

        Assert.Equal("booking.cancel_not_slot_owner", ex.Message);
        Assert.Equal(before, await StatusOfAsync(booking.Id));
        Assert.NotEqual(BookingStatus.Cancelled, before);
    }
}
