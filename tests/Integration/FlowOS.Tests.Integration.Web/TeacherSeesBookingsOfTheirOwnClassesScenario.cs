// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Web;

// #6294 — the two reads behind «Бронювання», on a real database. Teacher: the slots the actor owns or
// leads (the owner match runs as SQL over the owner_kind/owner_id complex property, which only a real
// provider can prove translates) → the bookings of exactly those slots, across studios and venue-less.
// Host: the studio's slots in the window → their bookings, so the window is the CLASS time (owner ruling
// on #6294 Q3), not the request time the retired read used.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class TeacherSeesBookingsOfTheirOwnClassesScenario
{
    private readonly ScenarioWorld _world;

    public TeacherSeesBookingsOfTheirOwnClassesScenario(ScenarioWorld world) => _world = world;

    [Fact]
    public async Task ATeacher_SeesBookingsOfClassesTheyOwnOrLead_AndNoneOfAColleaguesOrAnotherTeachers()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var otherTeacher = new PlatformActorId(Guid.NewGuid());
        var studio = TenantId.New();

        await using var schedulingDb = new SchedulingDbContext(_world.OptionsFor<SchedulingDbContext>());
        var instructors = new StudioInstructorRepository(schedulingDb);
        var mine = StudioInstructor.Create(studio, "Оксана");
        mine.LinkActor(teacher);
        var colleague = StudioInstructor.Create(studio, "Ігор");
        await instructors.AddAsync(mine, CancellationToken.None);
        await instructors.AddAsync(colleague, CancellationToken.None);
        await instructors.SaveChangesAsync(CancellationToken.None);
        var hall = Hall.Create(studio, "Велика зала", capacity: 20);
        schedulingDb.Set<Hall>().Add(hall);
        await schedulingDb.SaveChangesAsync(CancellationToken.None);

        var parkClass = Slot(null, "Йога у парку", 10, owner: SlotOwner.Practitioner(teacher));
        var rentedHall = Slot(studio, "Оренда залу", 12, hall.Id, owner: SlotOwner.Practitioner(teacher));
        var ledClass = Slot(studio, "Хатха-йога", 14, hall.Id, instructor: mine.Id);
        var colleaguesClass = Slot(studio, "Віньяса", 16, hall.Id, instructor: colleague.Id);
        var anotherTeachersPark = Slot(null, "Йога на пляжі", 10, owner: SlotOwner.Practitioner(otherTeacher));
        var slots = new ScheduleSlotRepository(schedulingDb);
        foreach (var s in new[] { parkClass, rentedHall, ledClass, colleaguesClass, anotherTeachersPark })
            await slots.AddAsync(s, CancellationToken.None);
        await slots.SaveChangesAsync(CancellationToken.None);

        await using var bookingDb = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var bookings = new BookingRepository(bookingDb);
        var inPark = Venueless(parkClass);
        var inRentedHall = InStudio(studio, rentedHall);
        var inLedClass = InStudio(studio, ledClass);
        foreach (var b in new[] { inPark, inRentedHall, inLedClass, InStudio(studio, colleaguesClass), Venueless(anotherTeachersPark) })
            await bookings.AddAsync(b, CancellationToken.None);
        await bookings.SaveChangesAsync(CancellationToken.None);

        var teacherSlots = await new GetTeacherSlotsInWindowQueryHandler(slots, instructors).HandleAsync(
            new GetTeacherSlotsInWindowQuery(teacher, _world.Clock.Now, _world.Clock.Now.AddDays(3)), CancellationToken.None);
        var seen = await new GetBookingsForSlotsQueryHandler(bookings).HandleAsync(
            new GetBookingsForSlotsQuery([.. teacherSlots.Select(s => s.Id)]), CancellationToken.None);

        Assert.Equal(
            new[] { parkClass.Id.Value, rentedHall.Id.Value, ledClass.Id.Value }.Order(),
            teacherSlots.Select(s => s.Id).Order());
        Assert.Equal(
            new[] { inPark.Id.Value, inRentedHall.Id.Value, inLedClass.Id.Value }.Order(),
            seen.Select(b => b.Id).Order());
        Assert.Equal(BookingSubjectKind.PlatformActor, seen.Single(b => b.Id == inPark.Id.Value).SubjectKind);
    }

    [Fact]
    public async Task TheHostWindow_IsTheClassTime_NotTheRequestTime()
    {
        var studio = TenantId.New();
        await using var schedulingDb = new SchedulingDbContext(_world.OptionsFor<SchedulingDbContext>());
        var hall = Hall.Create(studio, "Мала зала", capacity: 10);
        schedulingDb.Set<Hall>().Add(hall);
        await schedulingDb.SaveChangesAsync(CancellationToken.None);

        var tomorrow = Slot(studio, "Завтра", 10, hall.Id);
        var inThreeWeeks = Slot(studio, "За три тижні", 10, hall.Id, daysAhead: 21);
        var slots = new ScheduleSlotRepository(schedulingDb);
        await slots.AddAsync(tomorrow, CancellationToken.None);
        await slots.AddAsync(inThreeWeeks, CancellationToken.None);
        await slots.SaveChangesAsync(CancellationToken.None);

        await using var bookingDb = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var bookings = new BookingRepository(bookingDb);
        var bookedLongAgoForTomorrow = InStudio(studio, tomorrow, requestedAt: _world.Clock.Now.AddDays(-30));
        var bookedNowForLater = InStudio(studio, inThreeWeeks);
        await bookings.AddAsync(bookedLongAgoForTomorrow, CancellationToken.None);
        await bookings.AddAsync(bookedNowForLater, CancellationToken.None);
        await bookings.SaveChangesAsync(CancellationToken.None);

        var windowSlots = await new GetTenantSlotsInWindowQueryHandler(slots, new StudioInstructorRepository(schedulingDb)).HandleAsync(
            new GetTenantSlotsInWindowQuery(studio, _world.Clock.Now, _world.Clock.Now.AddDays(3)), CancellationToken.None);
        var seen = await new GetBookingsForSlotsQueryHandler(bookings).HandleAsync(
            new GetBookingsForSlotsQuery([.. windowSlots.Select(s => s.Id)]), CancellationToken.None);

        Assert.Equal(bookedLongAgoForTomorrow.Id.Value, Assert.Single(seen).Id);
    }

    private ScheduleSlot Slot(TenantId? tenant, string title, int hour, HallId? hall = null,
        StudioInstructorId? instructor = null, SlotOwner? owner = null, int daysAhead = 0)
    {
        var start = _world.Clock.Tomorrow(hour).AddDays(daysAhead);
        return ScheduleSlot.Create(tenant, title, new TimeRange(start, start.AddHours(1)), capacity: 10,
            discipline: "hatha-yoga", hallId: hall, instructorId: instructor, location: tenant is null ? "Park" : null, ownedBy: owner);
    }

    private BookingAggregate InStudio(TenantId studio, ScheduleSlot slot, DateTimeOffset? requestedAt = null) =>
        BookingAggregate.Create(studio, ClientId.New(), new SlotId(slot.Id.Value), tenantSuspended: false,
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: slot.ScheduledRange.StartUtc,
            nowUtc: requestedAt ?? _world.Clock.Now);

    private BookingAggregate Venueless(ScheduleSlot slot) =>
        BookingAggregate.CreateForVenuelessEvent(new PlatformActorId(Guid.NewGuid()), new SlotId(slot.Id.Value),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: slot.ScheduledRange.StartUtc,
            nowUtc: _world.Clock.Now);
}
