using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #3006 — the teacher must not be able to take a seat in their own class.
//
// The issue was established from the ABSENCE of matches: Booking.Create never receives the slot's
// instructor, so the rule cannot be expressed, and no caller checks it either. Absence proves only that
// the rule is missing in the shape searched for — so this scenario books the class through the real
// handlers the public booking endpoint uses, against a real database, with the instructor genuinely
// linked to the booking actor. If the seat is taken, the hole is not inferred, it is demonstrated.
//
// It is the same confusion #2719 fixed one layer up: a StudioInstructor row is not a person (ADR-0016),
// and the bridge to the person is StudioInstructor.LinkedActorId. That fix removed the «Записатися»
// BUTTON from the teacher's own class. A button is not a rule — every other entry point (public API,
// admin, Telegram, reschedule) still leads to the same unguarded handler, which is what this asserts.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class HostBooksTheClassTheyTeachScenario
{
    private readonly ScenarioWorld _world;

    public HostBooksTheClassTheyTeachScenario(ScenarioWorld world) => _world = world;

    [Fact]
    public async Task TheTeacher_CannotBookTheClassTheyAreTeaching()
    {
        var tenant = TenantId.New();
        var teacherActor = new PlatformActorId(Guid.NewGuid());
        var slotId = await AClassTaughtByAsync(tenant, teacherActor);

        var booking = () => BookAsAsync(tenant, teacherActor, "teacher@example.test", slotId);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(booking);
        Assert.Equal("booking.instructor_cannot_book_own_class", refusal.Message);
    }

    // The other half of the rule: it must refuse the TEACHER, not everyone. A guard that also turns away
    // students is not a stricter version of this fix — it is a worse bug, and one no single-case test
    // would catch.
    [Fact]
    public async Task AStudent_CanStillBookTheSameClass()
    {
        var tenant = TenantId.New();
        var teacherActor = new PlatformActorId(Guid.NewGuid());
        var studentActor = new PlatformActorId(Guid.NewGuid());
        var slotId = await AClassTaughtByAsync(tenant, teacherActor);

        var booking = await BookAsAsync(tenant, studentActor, "student@example.test", slotId);

        Assert.NotEqual(Guid.Empty, booking);
    }

    // A teacher on the roster is still a person elsewhere: teaching Tuesday's class is no reason to be
    // refused a seat in someone else's Wednesday one.
    [Fact]
    public async Task TheTeacher_CanBookAClassSomeoneElseTeaches()
    {
        var tenant = TenantId.New();
        var teacherActor = new PlatformActorId(Guid.NewGuid());
        var colleagueActor = new PlatformActorId(Guid.NewGuid());
        await AClassTaughtByAsync(tenant, teacherActor);
        var colleaguesClass = await AClassTaughtByAsync(tenant, colleagueActor);

        var booking = await BookAsAsync(tenant, teacherActor, "teacher2@example.test", colleaguesClass);

        Assert.NotEqual(Guid.Empty, booking);
    }

    // ── the world: a studio, a linked teacher, and a class they are assigned to teach ────────────────

    private async Task<Guid> AClassTaughtByAsync(TenantId tenant, PlatformActorId actor)
    {
        await using var db = new SchedulingDbContext(_world.OptionsFor<SchedulingDbContext>());

        // DEC-032 — the link is what makes the roster row a person. Without it there is nobody to refuse.
        var instructor = StudioInstructor.Create(tenant, "Оксана");
        instructor.LinkActor(actor);
        var instructors = new StudioInstructorRepository(db);
        await instructors.AddAsync(instructor, CancellationToken.None);
        await instructors.SaveChangesAsync(CancellationToken.None);

        var hall = Hall.Create(tenant, "Велика зала", capacity: 20);
        db.Set<Hall>().Add(hall);
        await db.SaveChangesAsync(CancellationToken.None);

        var start = _world.Clock.Tomorrow(10);
        var slot = ScheduleSlot.Create(
            tenant, "Хатха-йога", new TimeRange(start, start.AddHours(1)),
            capacity: 12, discipline: "hatha-yoga", hallId: hall.Id, instructorId: instructor.Id);
        slot.OpenBooking();

        var slots = new ScheduleSlotRepository(db);
        await slots.AddAsync(slot, CancellationToken.None);
        await slots.SaveChangesAsync(CancellationToken.None);

        return slot.Id.Value;
    }

    // The booking chain exactly as PublicBookingEndpoints runs it: actor → the tenant's CRM client
    // (DEC-032), then the booking handler. Simulating either half would test the simulation.
    private async Task<Guid> BookAsAsync(TenantId tenant, PlatformActorId actor, string email, Guid slotId)
    {
        await using var crmDb = new CrmDbContext(_world.OptionsFor<CrmDbContext>());
        var crmClientId = await new ResolveOrCreateLinkedClientHandler(new ClientRepository(crmDb))
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenant, actor, email), CancellationToken.None);

        await using var schedulingDb = new SchedulingDbContext(_world.OptionsFor<SchedulingDbContext>());
        var bookerIsSlotInstructor = await new IsActorSlotInstructorHandler(
                new ScheduleSlotRepository(schedulingDb), new StudioInstructorRepository(schedulingDb))
            .HandleAsync(new IsActorSlotInstructorQuery(new ScheduleSlotId(slotId), actor), CancellationToken.None);

        await using var bookingDb = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var booking = await new CreateBookingHandler(new BookingRepository(bookingDb))
            .HandleAsync(new CreateBookingCommand(
                tenant, new ClientId(crmClientId.Value), new SlotId(slotId),
                SlotCapacity: 12, TenantSuspended: false,
                BookerIsSlotInstructor: bookerIsSlotInstructor,
                SlotStatusIsBookingOpen: true,
                SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1))
            { Author = BookingAuthor.Person }, CancellationToken.None);

        return booking.Id;
    }
}
