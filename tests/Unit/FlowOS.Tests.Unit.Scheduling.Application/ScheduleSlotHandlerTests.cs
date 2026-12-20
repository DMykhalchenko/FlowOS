using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class ScheduleSlotHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    // #3351 — many of these slots go through the real CreateScheduleSlotHandler/CreateSlotSeriesHandler,
    // which now refuse a past start; a literal DateTimeOffset.UtcNow captured here is already past by the
    // time the guard runs.
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.AddMinutes(5);
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private const string DefaultTitle = "Morning Flow";
    // Shared placeholder space for tests that exercise a handler with no IHallRepository dependency
    // (Open/Cancel/GetForEdit/GetTenantSchedule) or that intentionally throw before hall resolution.
    private static readonly HallId Space = HallId.New();

    // A FakeHallRepository pre-seeded with the tenant's default space, for handlers that resolve
    // "no HallId given" to the studio's own hall (#2534) — otherwise those calls now throw
    // schedule.studio_has_no_space before ever reaching the invariant the test means to exercise.
    private static async Task<FakeHallRepository> SeededHallsAsync()
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Tenant, "Default Studio Space", 100), CancellationToken.None);
        return halls;
    }

    // ── CreateScheduleSlotHandler ─────────────────────────────────────────

    // #3659 (owner ruling, variant 3, 2026-08-07) — creation opens for booking immediately by default;
    // staying a Draft is now the deliberate exception (OpenForBooking: false), not the silent outcome
    // of every create.
    [Fact]
    public async Task CreateSlot_ValidInput_PersistsAndReturnsDto()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, "Hatha"), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, dto.Id);
        Assert.Equal("BookingOpen", dto.Status);
        Assert.Equal(10, dto.Capacity);
        Assert.Equal(DefaultTitle, dto.Title);
    }

    [Fact]
    public async Task CreateSlot_OpenForBookingFalse_StaysDraft()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, "Hatha", OpenForBooking: false), CancellationToken.None);

        Assert.Equal("Draft", dto.Status);
    }

    [Fact]
    public async Task CreateSlot_InvalidTimeRange_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(Tenant, DefaultTitle, Later, Now, 10, "Hatha"), CancellationToken.None));
    }

    [Fact]
    public async Task CreateSlot_ZeroCapacity_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 0, "Hatha"), CancellationToken.None));
    }

    [Fact]
    public async Task CreateSlot_WithDiscipline_PersistsDisciplineSlug()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, Discipline: "Ashtanga Mysore"),
            CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal("Ashtanga Mysore", stored.Discipline);
    }

    // #2093 — the discipline must belong to the declared taxonomy; previously any string was accepted.
    [Fact]
    public async Task CreateSlot_WithUnknownDiscipline_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository(), new RejectingDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, Discipline: "Not A Real Discipline"),
                CancellationToken.None));

        Assert.Equal("schedule.discipline_unknown", ex.Message);
    }

    [Fact]
    public async Task CreateSlot_WithDescription_PersistsDescription()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, "Hatha", Description: "A gentle morning practice."),
            CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal("A gentle morning practice.", stored.Description);
    }

    // #6479 — a venue-less (TenantId: null) create needs its OWN display location and (optional) GPS
    // point, since it has no hall.Name for the handler to fall back to.
    // #7673 — a class made confidential from the wizard's step 4: stored on the new slot, for a practitioner-owned one.
    [Fact]
    public async Task CreateSlot_Venueless_CanBeMadeConfidentialFromTheStart()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(TenantId: null, DefaultTitle, Now, Later, 10, "Hatha", CreatedByActorId: PlatformActorId.New(), Location: "Park", Confidential: true),
            CancellationToken.None);

        Assert.True((await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None))!.Confidential);
    }

    [Fact]
    public async Task CreateSlot_Venueless_PersistsPractitionerOwnerLocationAndGeoLocation()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());
        var actorId = PlatformActorId.New();
        var geo = GeoCoordinates.Create(50.45, 30.52);

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(
                TenantId: null, DefaultTitle, Now, Later, 10, "Hatha",
                CreatedByActorId: actorId, Location: "Shevchenko Park, main entrance", GeoLocation: geo),
            CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Null(stored!.TenantId);
        Assert.Equal(SlotOwner.Practitioner(actorId), stored.Owner);
        Assert.Equal(geo, stored.GeoLocation);
        var created = Assert.Single(stored.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal("Shevchenko Park, main entrance", created.Location);
    }

    // INV-SCH-005 — a venue-less slot with no owner named has nobody to belong to.
    [Fact]
    public async Task CreateSlot_Venueless_NoActorId_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(TenantId: null, DefaultTitle, Now, Later, 10, "Hatha"),
                CancellationToken.None));

        Assert.Equal("schedule.slot_owner_required", ex.Message);
    }

    // Regression guard for the handler's own `command.Location ?? hall?.Name` wiring: a tenant-owned
    // create with no explicit Location must keep falling back to the resolved hall's name, unchanged.
    [Fact]
    public async Task CreateSlot_TenantOwned_NoExplicitLocation_FallsBackToHallName()
    {
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio Hall A", 30);
        await halls.AddAsync(hall, CancellationToken.None);
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, "Hatha"), CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        var created = Assert.Single(stored!.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal("Studio Hall A", created.Location);
    }

    [Fact]
    public async Task CreateSlot_WithoutDescription_PersistsNull()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, "Hatha"), CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Null(stored.Description);
    }

    [Fact]
    public async Task CreateSlot_WithPrice_PersistsKopecks()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, "Hatha", PriceKopecks: 25000),
            CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal(25000, stored.PriceKopecks);
    }

    [Fact]
    public async Task CreateSlot_WithoutPrice_PersistsNull()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, "Hatha"), CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Null(stored.PriceKopecks);
    }

    [Fact]
    public async Task CreateSlot_WithHall_CapacityWithinHall_PersistsHallId()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var handler = new CreateScheduleSlotHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 15, "Hatha", HallId: hall.Id),
            CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal(hall.Id, stored.HallId);
        Assert.Equal(15, dto.Capacity);
    }

    [Fact]
    public async Task CreateSlot_WithHall_CapacityExceedsHall_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 10);
        await halls.AddAsync(hall, CancellationToken.None);
        var handler = new CreateScheduleSlotHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 11, "Hatha", HallId: hall.Id),
                CancellationToken.None));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
    }

    [Fact]
    public async Task CreateSlot_WithUnknownHall_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 5, "Hatha", HallId: HallId.New()),
                CancellationToken.None));

        Assert.Equal("schedule.hall_not_found", ex.Message);
    }

    // ── Availability (#3352) — hall/instructor overlap guard ─────────────

    [Fact]
    public async Task CreateSlot_OverlappingSameHall_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = await SeededHallsAsync();
        var hall = (await halls.GetByTenantAsync(Tenant, CancellationToken.None))[0];
        var handler = new CreateScheduleSlotHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Existing", Now, Later, 10, "Hatha", HallId: hall.Id),
            CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(Tenant, "New", Now.AddMinutes(30), Later.AddMinutes(30), 10, "Hatha", HallId: hall.Id),
                CancellationToken.None));

        Assert.Equal("schedule.hall_unavailable", ex.Message);
    }

    [Fact]
    public async Task CreateSlot_OverlappingSameInstructor_DifferentHall_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hallA = Hall.Create(Tenant, "Studio A", 20);
        var hallB = Hall.Create(Tenant, "Studio B", 20);
        await halls.AddAsync(hallA, CancellationToken.None);
        await halls.AddAsync(hallB, CancellationToken.None);
        var instructor = StudioInstructorId.New();
        var handler = new CreateScheduleSlotHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Existing", Now, Later, 10, "Hatha", HallId: hallA.Id, InstructorId: instructor),
            CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(Tenant, "New", Now.AddMinutes(30), Later.AddMinutes(30), 10, "Hatha", HallId: hallB.Id, InstructorId: instructor),
                CancellationToken.None));

        Assert.Equal("schedule.instructor_unavailable", ex.Message);
    }

    // Boundary: back-to-back classes (one ends exactly when the other starts) are NOT an overlap.
    [Fact]
    public async Task CreateSlot_AdjacentNotOverlapping_Succeeds()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = await SeededHallsAsync();
        var hall = (await halls.GetByTenantAsync(Tenant, CancellationToken.None))[0];
        var handler = new CreateScheduleSlotHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "First", Now, Later, 10, "Hatha", HallId: hall.Id),
            CancellationToken.None);

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Second", Later, Later.AddHours(1), 10, "Hatha", HallId: hall.Id),
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, dto.Id);
    }

    [Fact]
    public async Task CreateSlot_OverlappingButCancelledSlot_Succeeds()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = await SeededHallsAsync();
        var hall = (await halls.GetByTenantAsync(Tenant, CancellationToken.None))[0];
        var handler = new CreateScheduleSlotHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var existing = ScheduleSlot.Create(Tenant, "Existing", new TimeRange(Now, Later), 10, "Hatha", hall.Id);
        existing.Cancel("ops.cancelled", Now.AddMinutes(-1));
        await repo.AddAsync(existing, CancellationToken.None);

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "New", Now.AddMinutes(30), Later.AddMinutes(30), 10, "Hatha", HallId: hall.Id),
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, dto.Id);
    }

    [Fact]
    public async Task CreateSeries_OccurrenceOverlapsAnExistingSlot_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = await SeededHallsAsync();
        var hall = (await halls.GetByTenantAsync(Tenant, CancellationToken.None))[0];

        var start = Now.AddDays(30);
        // Collides with the THIRD generated occurrence (start+14), not the first.
        var conflicting = ScheduleSlot.Create(Tenant, "Blocker", new TimeRange(start.AddDays(14), start.AddDays(14).AddHours(1)), 10, "Hatha", hall.Id);
        await repo.AddAsync(conflicting, CancellationToken.None);

        var handler = new CreateSlotSeriesHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateSlotSeriesCommand(Tenant, DefaultTitle, start, start.AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 4, HallId: hall.Id),
                CancellationToken.None));

        Assert.Equal("schedule.hall_unavailable", ex.Message);
    }

    [Fact]
    public async Task UpdateSlot_MovedIntoAnotherSlotsTime_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);

        var occupied = ScheduleSlot.Create(Tenant, "Occupied", new TimeRange(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 10, "Hatha", hall.Id);
        await repo.AddAsync(occupied, CancellationToken.None);

        var movable = ScheduleSlot.Create(Tenant, "Movable", new TimeRange(Now.AddDays(2), Now.AddDays(2).AddHours(1)), 10, "Hatha", hall.Id);
        await repo.AddAsync(movable, CancellationToken.None);

        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(Tenant, movable.Id, "Movable", Now.AddDays(1), Now.AddDays(1).AddHours(1), 10, "Hatha", HallId: hall.Id),
                CancellationToken.None));

        Assert.Equal("schedule.hall_unavailable", ex.Message);
    }

    // A resubmission of a slot's OWN unchanged (or merely detail-edited) time/hall must never conflict
    // with itself — excludeSlotId is what makes an ordinary "fix the title" edit possible at all.
    [Fact]
    public async Task UpdateSlot_UnchangedTimeAndHall_NeverConflictsWithItself()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);

        var slot = ScheduleSlot.Create(Tenant, "Original", new TimeRange(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 10, "Hatha", hall.Id);
        await repo.AddAsync(slot, CancellationToken.None);

        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var dto = await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, "Retitled", Now.AddDays(1), Now.AddDays(1).AddHours(1), 10, "Hatha", HallId: hall.Id),
            CancellationToken.None);

        Assert.Equal("Retitled", dto.Title);
    }

    // ── UpdateScheduleSlotHandler · seats against the booked count (#9039) ──

    private static async Task<(UpdateScheduleSlotHandler Handler, ScheduleSlot Slot, FakeSlotBookedCountReader Reader)> BookedRigAsync(int seats, int booked)
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var slot = ScheduleSlot.Create(Tenant, "Flow", new TimeRange(Now.AddDays(1), Now.AddDays(1).AddHours(1)), seats, "Hatha", hall.Id);
        await repo.AddAsync(slot, CancellationToken.None);
        var reader = new FakeSlotBookedCountReader().Booked(slot.Id, booked);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader(), bookedCounts: reader);
        return (handler, slot, reader);
    }

    private static UpdateScheduleSlotCommand EditSeats(ScheduleSlot slot, int seats, string title = "Flow")
        => new(Tenant, slot.Id, title, Now.AddDays(1), Now.AddDays(1).AddHours(1), seats, "Hatha", HallId: slot.HallId);

    [Fact]
    public async Task UpdateSlot_FewerSeatsThanBooked_IsRefused_AndTheClassKeepsItsSeats()
    {
        var (handler, slot, _) = await BookedRigAsync(seats: 4, booked: 3);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(EditSeats(slot, 2), CancellationToken.None));

        Assert.Equal("scheduling.capacity_below_booked", ex.Message);
        Assert.Equal(4, slot.Capacity);
    }

    [Fact]
    public async Task UpdateSlot_SeatsEqualToBooked_Saves()
    {
        var (handler, slot, _) = await BookedRigAsync(seats: 4, booked: 3);

        var dto = await handler.HandleAsync(EditSeats(slot, 3), CancellationToken.None);

        Assert.Equal(3, dto.Capacity);
    }

    // The count is a read of another module: an edit that leaves the seats alone does not pay for it, and a class already over its seats can still be retitled.
    [Fact]
    public async Task UpdateSlot_SeatsUnchanged_DoesNotAskForTheBookedCount_AndSaves()
    {
        var (handler, slot, reader) = await BookedRigAsync(seats: 2, booked: 3);

        var dto = await handler.HandleAsync(EditSeats(slot, 2, title: "Retitled"), CancellationToken.None);

        Assert.Equal("Retitled", dto.Title);
        Assert.Equal(0, reader.Asked);
    }

    // ── CreateSlotSeriesHandler (#2171) ──────────────────────────────────

    // #2093
    [Fact]
    public async Task CreateSeries_WithUnknownDiscipline_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, new FakeHallRepository(), new RejectingDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var start = Now.AddDays(30);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateSlotSeriesCommand(Tenant, DefaultTitle, start, start.AddHours(1), 10, RecurrenceFrequency.Weekly,
                    OccurrenceCount: 4, Discipline: "Not A Real Discipline"),
                CancellationToken.None));

        Assert.Equal("schedule.discipline_unknown", ex.Message);
    }

    // #3659 (owner ruling, variant 3) — same unconditional default as CreateScheduleSlotHandler: every
    // generated occurrence opens for booking immediately unless the host explicitly saved the series
    // as a draft.
    [Fact]
    public async Task CreateSeries_ValidInput_EveryOccurrenceOpensForBookingByDefault()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var result = await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, DefaultTitle, Now.AddDays(30), Now.AddDays(30).AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 3),
            CancellationToken.None);

        Assert.All(result, dto => Assert.Equal("BookingOpen", dto.Status));
    }

    [Fact]
    public async Task CreateSeries_OpenForBookingFalse_EveryOccurrenceStaysDraft()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var result = await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, DefaultTitle, Now.AddDays(30), Now.AddDays(30).AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 3, OpenForBooking: false),
            CancellationToken.None);

        Assert.All(result, dto => Assert.Equal("Draft", dto.Status));
    }

    // #4599 — the fix under test: every occurrence still transitions to BookingOpen (still individually
    // bookable), but a multi-occurrence series raises exactly ONE SlotSeriesOpened (on the first
    // occurrence, by start time) instead of one BookingOpened per occurrence — so a fan-out consumer
    // hears "N classes scheduled" once, not N near-identical messages.
    [Fact]
    public async Task CreateSeries_MultipleOccurrences_RaisesOneSeriesEvent_AndNoIndividualBookingOpened()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var start = Now.AddDays(30);
        var result = await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, DefaultTitle, start, start.AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 4),
            CancellationToken.None);

        Assert.All(result, dto => Assert.Equal("BookingOpen", dto.Status));

        var stored = await repo.GetByTenantAsync(Tenant, 0, 100, CancellationToken.None);
        var allEvents = stored.SelectMany(s => s.DomainEvents).ToList();

        Assert.Empty(allEvents.OfType<BookingOpened>());
        var seriesEvent = Assert.Single(allEvents.OfType<SlotSeriesOpened>());
        Assert.Equal(4, seriesEvent.OccurrenceCount);
        Assert.Equal(start, seriesEvent.FirstOccurrenceStartUtc);

        var firstOccurrence = stored.OrderBy(s => s.ScheduledRange.StartUtc).First();
        Assert.Contains(seriesEvent, firstOccurrence.DomainEvents);
    }

    // A series command asked for exactly one occurrence must still behave like an ordinary single-slot
    // create: its own BookingOpened, no batch event — nothing to collapse.
    [Fact]
    public async Task CreateSeries_SingleOccurrence_AnnouncesIndividuallyLikeBefore()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, DefaultTitle, Now.AddDays(30), Now.AddDays(30).AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 1),
            CancellationToken.None);

        var stored = await repo.GetByTenantAsync(Tenant, 0, 100, CancellationToken.None);
        var allEvents = stored.SelectMany(s => s.DomainEvents).ToList();

        Assert.Single(allEvents.OfType<BookingOpened>());
        Assert.Empty(allEvents.OfType<SlotSeriesOpened>());
    }

    // Mirrors CreateSeries_MultipleOccurrences_... for the draft path: nothing opens for booking, so
    // nothing should announce at all — neither per-occurrence nor as a batch.
    [Fact]
    public async Task CreateSeries_OpenForBookingFalse_RaisesNoBookingEventsAtAll()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, DefaultTitle, Now.AddDays(30), Now.AddDays(30).AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 3, OpenForBooking: false),
            CancellationToken.None);

        var stored = await repo.GetByTenantAsync(Tenant, 0, 100, CancellationToken.None);
        var allEvents = stored.SelectMany(s => s.DomainEvents).ToList();

        Assert.Empty(allEvents.OfType<BookingOpened>());
        Assert.Empty(allEvents.OfType<SlotSeriesOpened>());
    }

    [Fact]
    public async Task CreateSeries_WeeklyByCount_GeneratesNSlotsSharingGroupIdWithAdvancingDates()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var start = Now.AddDays(30);
        var end = start.AddHours(1);
        var result = await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, DefaultTitle, start, end, 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 4),
            CancellationToken.None);

        Assert.Equal(4, result.Count);

        var stored = await repo.GetByTenantAsync(Tenant, 0, 100, CancellationToken.None);
        Assert.Equal(4, stored.Count);

        var groupIds = stored.Select(s => s.RecurrenceGroupId).Distinct().ToList();
        var groupId = Assert.Single(groupIds);
        Assert.NotNull(groupId);
        Assert.NotEqual(Guid.Empty, groupId!.Value);

        var starts = stored.Select(s => s.ScheduledRange.StartUtc).OrderBy(x => x).ToList();
        Assert.Equal(start, starts[0]);
        Assert.Equal(start.AddDays(7), starts[1]);
        Assert.Equal(start.AddDays(14), starts[2]);
        Assert.Equal(start.AddDays(21), starts[3]);
        Assert.All(stored, s => Assert.Equal(TimeSpan.FromHours(1), s.ScheduledRange.EndUtc - s.ScheduledRange.StartUtc));
    }

    [Fact]
    public async Task CreateSeries_Monthly_AdvancesByOneMonth()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var start = Now.AddDays(30);
        var result = await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, DefaultTitle, start, start.AddHours(2), 10, RecurrenceFrequency.Monthly, Discipline: "Hatha", OccurrenceCount: 3),
            CancellationToken.None);

        Assert.Equal(3, result.Count);
        var starts = result.Select(r => r.StartUtc).OrderBy(x => x).ToList();
        Assert.Equal(start, starts[0]);
        Assert.Equal(start.AddMonths(1), starts[1]);
        Assert.Equal(start.AddMonths(2), starts[2]);
    }

    [Fact]
    public async Task CreateSeries_ByUntilDate_BoundsToInclusiveRange()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var start = Now.AddDays(30);
        // Weekly occurrences at start, +7, +14, +21; until start+15 → keeps the first three (start+21 is
        // past the bound).
        var until = start.AddDays(15);
        var result = await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, DefaultTitle, start, start.AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", UntilUtc: until),
            CancellationToken.None);

        Assert.Equal(3, result.Count);
        Assert.All(result, r => Assert.True(r.StartUtc <= until));
    }

    [Fact]
    public async Task CreateSeries_CountBelowOne_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateSlotSeriesCommand(Tenant, DefaultTitle, Now, Later, 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 0),
                CancellationToken.None));

        Assert.Equal("schedule.recurrence_count_invalid", ex.Message);
    }

    [Fact]
    public async Task CreateSeries_CountExceedsMax_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateSlotSeriesCommand(Tenant, DefaultTitle, Now, Later, 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: CreateSlotSeriesHandler.MaxOccurrences + 1),
                CancellationToken.None));

        Assert.Equal("schedule.recurrence_count_exceeds_max", ex.Message);
    }

    [Fact]
    public async Task CreateSeries_UntilBeforeStart_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var start = Now.AddDays(30);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateSlotSeriesCommand(Tenant, DefaultTitle, start, start.AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", UntilUtc: start.AddDays(-1)),
                CancellationToken.None));

        Assert.Equal("schedule.recurrence_until_before_start", ex.Message);
    }

    [Fact]
    public async Task CreateSeries_NoTerminator_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateSlotSeriesCommand(Tenant, DefaultTitle, Now, Later, 10, RecurrenceFrequency.Weekly, Discipline: "Hatha"),
                CancellationToken.None));

        Assert.Equal("schedule.recurrence_end_required", ex.Message);
    }

    [Fact]
    public async Task CreateSeries_InvalidFrequency_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateSlotSeriesCommand(Tenant, DefaultTitle, Now, Later, 10, (RecurrenceFrequency)99, Discipline: "Hatha", OccurrenceCount: 3),
                CancellationToken.None));

        Assert.Equal("schedule.recurrence_frequency_invalid", ex.Message);
    }

    [Fact]
    public async Task CreateSeries_UntilDate_CapsAtMaxOccurrences()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var start = Now.AddDays(30);
        // A weekly series over 5 years would be ~260 occurrences — the hard cap keeps it to 52.
        var result = await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, DefaultTitle, start, start.AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", UntilUtc: start.AddYears(5)),
            CancellationToken.None);

        Assert.Equal(CreateSlotSeriesHandler.MaxOccurrences, result.Count);
    }

    // ── OpenSlotForBookingHandler ─────────────────────────────────────────

    [Fact]
    public async Task OpenSlot_ExistingDraftSlot_TransitionsToBookingOpen()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 5, "Hatha", Space);
        await repo.AddAsync(slot, CancellationToken.None);

        var handler = new OpenSlotForBookingHandler(repo);
        var dto = await handler.HandleAsync(
            new OpenSlotForBookingCommand(Tenant, slot.Id), CancellationToken.None);

        Assert.Equal("BookingOpen", dto.Status);
    }

    [Fact]
    public async Task OpenSlot_NotFound_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new OpenSlotForBookingHandler(repo);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new OpenSlotForBookingCommand(Tenant, FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId.New()),
                CancellationToken.None));
    }

    [Fact]
    public async Task OpenSlot_WrongTenant_NotFound()
    {
        var otherTenant = TenantId.New();
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 5, "Hatha", Space);
        await repo.AddAsync(slot, CancellationToken.None);

        var handler = new OpenSlotForBookingHandler(repo);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new OpenSlotForBookingCommand(otherTenant, slot.Id), CancellationToken.None));
    }

    // ── CancelSlotHandler ────────────────────────────────────────────────

    [Fact]
    public async Task CancelSlot_ExistingSlot_TransitionsToCancelled()
    {
        var repo = new FakeScheduleSlotRepository();
        // #3230 — cancel is refused once the class has started, so this slot must be future (Now is captured
        // at class-load and is already micro-stale at execution): CancelSlotHandler passes DateTimeOffset.UtcNow.
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now.AddHours(1), Now.AddHours(2)), 5, "Hatha", Space);
        await repo.AddAsync(slot, CancellationToken.None);

        var handler = new CancelSlotHandler(repo);
        var dto = await handler.HandleAsync(
            new CancelSlotCommand(Tenant, slot.Id, "weather"), CancellationToken.None);

        Assert.Equal("Cancelled", dto.Status);
    }

    // #7673 (D49-D12, D52-X10) — the leader's confidentiality switch through the edit: only where the leader owns the data, locked once anyone is booked.
    private static async Task<(FakeScheduleSlotRepository Repo, UpdateScheduleSlotHandler Handler, ScheduleSlot Slot, PlatformActorId Actor)> OwnVenuelessClassAsync(ISlotBookedCountReader? counts = null, bool studioOwned = false)
    {
        var repo = new FakeScheduleSlotRepository();
        var actor = new PlatformActorId(Guid.NewGuid());
        var halls = await SeededHallsAsync();
        var hallId = (await halls.GetByTenantAsync(Tenant, CancellationToken.None))[0].Id;
        var slot = studioOwned
            ? ScheduleSlot.Create(Tenant, DefaultTitle, new(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 5, "Yin", hallId)
            : ScheduleSlot.Create(null, DefaultTitle, new(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 5, "Yin", null, location: "Park", ownedBy: SlotOwner.Practitioner(actor));
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader(), bookedCounts: counts);
        return (repo, handler, slot, actor);
    }

    private static UpdateScheduleSlotCommand EditConfidential(ScheduleSlot slot, PlatformActorId actor, bool? confidential)
        => new(null, slot.Id, DefaultTitle, Now.AddDays(1), Now.AddDays(1).AddHours(1), 5, Discipline: "Yin", RequestingActorId: actor, Confidential: confidential);

    [Fact]
    public async Task UpdateSlot_Confidential_OnAPractitionersOwnClass_SwitchesItOn_AndNullLeavesIt()
    {
        var (repo, handler, slot, actor) = await OwnVenuelessClassAsync(new FakeSlotBookedCountReader());

        await handler.HandleAsync(EditConfidential(slot, actor, true), CancellationToken.None);
        Assert.True((await repo.FindByIdAsync(slot.Id, CancellationToken.None))!.Confidential);

        await handler.HandleAsync(EditConfidential(slot, actor, null), CancellationToken.None);
        Assert.True((await repo.FindByIdAsync(slot.Id, CancellationToken.None))!.Confidential);
    }

    [Fact]
    public async Task UpdateSlot_Confidential_OnAStudiosOwnClass_IsRefused()
    {
        var (_, handler, slot, _) = await OwnVenuelessClassAsync(new FakeSlotBookedCountReader(), studioOwned: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, Now.AddDays(1), Now.AddDays(1).AddHours(1), 5, HallId: slot.HallId, Discipline: "Yin", Confidential: true), CancellationToken.None));

        Assert.Equal("schedule.confidential_requires_leader_owned", ex.Message);
    }

    [Fact]
    public async Task UpdateSlot_Confidential_SwitchingOff_IsLockedOnceAnyoneHasBooked_ButNotBefore()
    {
        var counts = new FakeSlotBookedCountReader();
        var (repo, handler, slot, actor) = await OwnVenuelessClassAsync(counts);
        await handler.HandleAsync(EditConfidential(slot, actor, true), CancellationToken.None);

        counts.Booked(slot.Id, 1);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(EditConfidential(slot, actor, false), CancellationToken.None));
        Assert.Equal("schedule.confidential_locked", ex.Message);
        Assert.True((await repo.FindByIdAsync(slot.Id, CancellationToken.None))!.Confidential);

        // The edit form resubmits the current value: silent, and the booking count is not even read for it.
        await handler.HandleAsync(EditConfidential(slot, actor, true), CancellationToken.None);

        counts.Booked(slot.Id, 0);
        await handler.HandleAsync(EditConfidential(slot, actor, false), CancellationToken.None);
        Assert.False((await repo.FindByIdAsync(slot.Id, CancellationToken.None))!.Confidential);
    }

    [Fact]
    public async Task UpdateSlot_Confidential_SwitchingOff_WithNoCountReader_ReadsAsBooked()
    {
        var (repo, handler, slot, actor) = await OwnVenuelessClassAsync(counts: null);
        await handler.HandleAsync(EditConfidential(slot, actor, true), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(EditConfidential(slot, actor, false), CancellationToken.None));
        Assert.True((await repo.FindByIdAsync(slot.Id, CancellationToken.None))!.Confidential);
    }

    // #6523 — the manage page's own «Скасувати подію», by the owning practitioner.
    [Fact]
    public async Task CancelSlot_VenuelessSlot_OwningActor_TransitionsToCancelled()
    {
        var repo = new FakeScheduleSlotRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slot = ScheduleSlot.Create(null, DefaultTitle, new(Now.AddHours(1), Now.AddHours(2)), 5, "Hatha", null, location: "Park", ownedBy: SlotOwner.Practitioner(actorId));
        await repo.AddAsync(slot, CancellationToken.None);

        var handler = new CancelSlotHandler(repo);
        var dto = await handler.HandleAsync(
            new CancelSlotCommand(TenantId: null, slot.Id, "weather", RequestingActorId: actorId), CancellationToken.None);

        Assert.Equal("Cancelled", dto.Status);
    }

    [Fact]
    public async Task CancelSlot_VenuelessSlot_WrongActor_Throws_AndDoesNotCancel()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(null, DefaultTitle, new(Now.AddHours(1), Now.AddHours(2)), 5, "Hatha", null, location: "Park", ownedBy: SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())));
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new CancelSlotHandler(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new CancelSlotCommand(TenantId: null, slot.Id, "weather", RequestingActorId: new PlatformActorId(Guid.NewGuid())), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        var stored = await repo.FindByIdAsync(slot.Id, CancellationToken.None);
        Assert.NotEqual("Cancelled", stored!.Status.ToString());
    }

    // ── UpdateScheduleSlotHandler (#2173) ────────────────────────────────

    // #6765 — one edit may change the type and the seat count together, and INV-SCH-006 ties the two. Both
    // directions must pass through the handler, whichever mutator the aggregate would refuse on its own.
    [Theory]
    [InlineData(ScheduleEventType.Class, 10, ScheduleEventType.Individual, 1)]
    [InlineData(ScheduleEventType.Individual, 1, ScheduleEventType.Class, 10)]
    public async Task UpdateSlot_RetypeAndResizeInOneEdit_SucceedsBothWays(
        ScheduleEventType from, int fromCapacity, ScheduleEventType to, int toCapacity)
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var start = Now.AddDays(1);
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(start, start.AddHours(1)), fromCapacity, discipline: "Hatha", hallId: hall.Id, eventType: from);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var dto = await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, start, start.AddHours(1), toCapacity, "Hatha", HallId: hall.Id, EventType: to),
            CancellationToken.None);

        Assert.Equal(to.ToString(), dto.EventType);
        Assert.Equal(toCapacity, dto.Capacity);
    }

    [Fact]
    public async Task UpdateSlot_ExistingSlot_AppliesTimeAndDetailChanges()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        // #3067 — the slot must start in the FUTURE for a time change to be legal. `Now` is captured at
        // class init, so `new(Now, Later)` is a class that began milliseconds ago, and moving one that has
        // begun is exactly what the new guard refuses. The fixture, not the guard, was the unrealistic part:
        // an editable slot is by definition one that has not run yet.
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 5, discipline: "Yin", hallId: hall.Id, priceKopecks: 10000);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var newStart = Now.AddDays(2);
        var newEnd = newStart.AddHours(2);
        var dto = await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, "Evening Flow", newStart, newEnd, 12, Discipline: "Ashtanga", PriceKopecks: 20000, Description: "New blurb"),
            CancellationToken.None);

        Assert.Equal("Evening Flow", dto.Title);
        Assert.Equal(12, dto.Capacity);

        var stored = await repo.FindAsync(slot.Id, Tenant, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal("Evening Flow", stored.Title);
        Assert.Equal("Ashtanga", stored.Discipline);
        Assert.Equal(20000, stored.PriceKopecks);
        Assert.Equal("New blurb", stored.Description);
        Assert.Equal(newStart, stored.ScheduledRange.StartUtc);
        Assert.Equal(newEnd, stored.ScheduledRange.EndUtc);
    }

    // DEC-250 (#7423) — the command threads the Web-composition «has bookings» fact into SetPaymentTerms.
    // Covers the WIRING the aggregate-level test cannot: a mis-wired HasBookings would pass every domain test
    // while silently disabling the lock in production.
    // The offer and the price are one pair (scheduling.discount_on_free_class): an edit that moves both is judged on how it LEAVES the class, whichever is applied first.
    private async Task<(FakeScheduleSlotRepository Repo, UpdateScheduleSlotHandler Handler, ScheduleSlot Slot, HallId Hall)> AnnouncedClassWithAnOfferAsync()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = await SeededHallsAsync();
        var hallId = (await halls.GetByTenantAsync(Tenant, CancellationToken.None))[0].Id;
        var half = PaymentTerms.Create(PaymentTiming.OnSite, TrialOffer.OfPercent(50));
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 5, discipline: "Yin", hallId: hallId, priceKopecks: 35000, paymentTerms: half);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());
        return (repo, handler, slot, hallId);
    }

    [Fact]
    public async Task UpdateSlot_PriceAway_AndTheOfferCleared_InOneEdit_Applies()
    {
        var (repo, handler, slot, hallId) = await AnnouncedClassWithAnOfferAsync();

        await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, Now.AddDays(1), Now.AddDays(1).AddHours(1), 5, "Yin", HallId: hallId, PriceKopecks: null, PaymentTerms: (PaymentTerms.Default, false)),
            CancellationToken.None);

        var stored = await repo.FindAsync(slot.Id, Tenant, CancellationToken.None);
        Assert.Null(stored!.PriceKopecks);
        Assert.Equal(PaymentTerms.Default, stored.PaymentTerms);
    }

    [Fact]
    public async Task UpdateSlot_PriceAway_WhileTheOfferStays_IsRefused_AndTheClassIsUntouched()
    {
        var (repo, handler, slot, hallId) = await AnnouncedClassWithAnOfferAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, Now.AddDays(1), Now.AddDays(1).AddHours(1), 5, "Yin", HallId: hallId, PriceKopecks: null),
                CancellationToken.None));

        Assert.Equal("scheduling.discount_on_free_class", ex.Message);
        var stored = await repo.FindAsync(slot.Id, Tenant, CancellationToken.None);
        Assert.Equal(35000, stored!.PriceKopecks);
    }

    [Fact]
    public async Task UpdateSlot_AnOfferAndAPriceChangedTogether_IsJudgedOnTheResult()
    {
        var (repo, handler, slot, hallId) = await AnnouncedClassWithAnOfferAsync();
        var free = PaymentTerms.Create(PaymentTiming.OnSite, TrialOffer.Free);

        await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, Now.AddDays(1), Now.AddDays(1).AddHours(1), 5, "Yin", HallId: hallId, PriceKopecks: 20000, PaymentTerms: (free, false)),
            CancellationToken.None);

        var stored = await repo.FindAsync(slot.Id, Tenant, CancellationToken.None);
        Assert.Equal(20000, stored!.PriceKopecks);
        Assert.Equal(free, stored.PaymentTerms);
    }

    [Fact]
    public async Task UpdateSlot_PaymentTerms_WithBookings_IsLocked()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = await SeededHallsAsync();
        var hallId = (await halls.GetByTenantAsync(Tenant, CancellationToken.None))[0].Id;
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 5, discipline: "Yin", hallId: hallId, priceKopecks: 35000);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var newTerms = PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.OfPercent(50));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, Now.AddDays(1), Now.AddDays(1).AddHours(1), 5, "Yin", HallId: hallId, PriceKopecks: 35000, PaymentTerms: (newTerms, true)),
                CancellationToken.None));

        Assert.Equal("schedule.payment_terms_locked", ex.Message);
        var stored = await repo.FindAsync(slot.Id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentTerms.Default, stored!.PaymentTerms);
    }

    [Fact]
    public async Task UpdateSlot_PaymentTerms_WithoutBookings_AppliesTerms()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = await SeededHallsAsync();
        var hallId = (await halls.GetByTenantAsync(Tenant, CancellationToken.None))[0].Id;
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 5, discipline: "Yin", hallId: hallId, priceKopecks: 35000);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var newTerms = PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.OfPercent(50));

        await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, Now.AddDays(1), Now.AddDays(1).AddHours(1), 5, "Yin", HallId: hallId, PriceKopecks: 35000, PaymentTerms: (newTerms, false)),
            CancellationToken.None);

        var stored = await repo.FindAsync(slot.Id, Tenant, CancellationToken.None);
        Assert.Equal(newTerms, stored!.PaymentTerms);
    }

    // #6523 — the manage page's own save, by the owning practitioner: no hall/instructor/availability
    // machinery reached at all (none of it applies with no tenant), matching UpdateVenuelessSlotAsync's
    // own field set (title/discipline/time/capacity/price/description only).
    [Fact]
    public async Task UpdateSlot_VenuelessSlot_OwningActor_AppliesChanges()
    {
        var repo = new FakeScheduleSlotRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slot = ScheduleSlot.Create(null, DefaultTitle, new(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 5, "Yin", null, location: "Park", priceKopecks: 10000, ownedBy: SlotOwner.Practitioner(actorId));
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var newStart = Now.AddDays(2);
        var newEnd = newStart.AddHours(2);
        var dto = await handler.HandleAsync(
            new UpdateScheduleSlotCommand(TenantId: null, slot.Id, "Evening Flow", newStart, newEnd, 12, Discipline: "Ashtanga", PriceKopecks: 20000, Description: "New blurb", RequestingActorId: actorId),
            CancellationToken.None);

        Assert.Equal("Evening Flow", dto.Title);
        Assert.Equal(12, dto.Capacity);

        var stored = await repo.FindByIdAsync(slot.Id, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal("Evening Flow", stored.Title);
        Assert.Equal("Ashtanga", stored.Discipline);
        Assert.Equal(20000, stored.PriceKopecks);
        Assert.Null(stored.HallId);
        Assert.Null(stored.TenantId);
    }

    [Fact]
    public async Task UpdateSlot_VenuelessSlot_WrongActor_Throws_AndDoesNotChange()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(null, DefaultTitle, new(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 5, "Yin", null, location: "Park", ownedBy: SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())));
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(TenantId: null, slot.Id, "Hijacked", Now.AddDays(2), Now.AddDays(2).AddHours(1), 12, Discipline: "Yin", RequestingActorId: new PlatformActorId(Guid.NewGuid())),
                CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        var stored = await repo.FindByIdAsync(slot.Id, CancellationToken.None);
        Assert.Equal(DefaultTitle, stored!.Title);
    }

    // The narrowed domain guard (#6523) still refuses naming a hall with no tenant to own it.
    [Fact]
    public async Task UpdateSlot_VenuelessSlot_WithHall_ThrowsHallRequiresTenant()
    {
        var repo = new FakeScheduleSlotRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slot = ScheduleSlot.Create(null, DefaultTitle, new(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 5, "Yin", null, location: "Park", ownedBy: SlotOwner.Practitioner(actorId));
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(TenantId: null, slot.Id, DefaultTitle, Now.AddDays(1), Now.AddDays(1).AddHours(1), 5, HallId: HallId.New(), Discipline: "Yin", RequestingActorId: actorId),
                CancellationToken.None));

        Assert.Equal("schedule.hall_requires_tenant", ex.Message);
    }

    // #4480 — admin substitution (AssignInstructor) is a session assignment too; reassigning onto a
    // linked practitioner who is Unavailable for the slot's time range must be refused, same as the
    // self-claim path (ClaimSlotHandlerTests.Claim_PractitionerUnavailableForRange_Throws).
    [Fact]
    public async Task UpdateSlot_ReassignInstructor_LinkedActorUnavailableForRange_Throws_AndDoesNotReassign()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var start = Now.AddDays(1);
        var end = start.AddHours(1);
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(start, end), 5, "Hatha", hall.Id);
        await repo.AddAsync(slot, CancellationToken.None);

        var actorId = new PlatformActorId(Guid.NewGuid());
        var instructors = new FakeStudioInstructorRepository();
        var instructor = StudioInstructor.Create(Tenant, "Olena Kovalenko");
        instructor.LinkActor(actorId);
        await instructors.AddAsync(instructor, CancellationToken.None);

        var availability = new FakePractitionerAvailabilityRepository();
        var unavailable = PractitionerAvailability.Create(actorId);
        unavailable.ReplaceRangesInWindow(start.AddHours(-1), end.AddHours(1), [new TimeRange(start, end)], start);
        availability.Add(unavailable);

        var handler = new UpdateScheduleSlotHandler(repo, halls, instructors, availability, new FakeDisciplineTaxonomyReader());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, start, end, 5, "Hatha", InstructorId: instructor.Id),
                CancellationToken.None));

        Assert.Equal("schedule.practitioner_calendar_unavailable", ex.Message);
        var stored = await repo.FindAsync(slot.Id, Tenant, CancellationToken.None);
        Assert.Null(stored!.InstructorId);
    }

    // #4480 — code-review finding on this Feature's own PR: rescheduling the TIME of a slot whose
    // instructor is unchanged must be checked too, not only an explicit reassignment. The instructor was
    // available when originally assigned; the reschedule is what creates the collision.
    [Fact]
    public async Task UpdateSlot_TimeOnlyReschedule_AlreadyAssignedInstructorNowUnavailableForNewRange_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);

        var actorId = new PlatformActorId(Guid.NewGuid());
        var instructors = new FakeStudioInstructorRepository();
        var instructor = StudioInstructor.Create(Tenant, "Olena Kovalenko");
        instructor.LinkActor(actorId);
        await instructors.AddAsync(instructor, CancellationToken.None);

        var originalStart = Now.AddDays(1);
        var originalEnd = originalStart.AddHours(1);
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(originalStart, originalEnd), 5, "Hatha", hall.Id, instructorId: instructor.Id);
        await repo.AddAsync(slot, CancellationToken.None);

        var newStart = Now.AddDays(2);
        var newEnd = newStart.AddHours(1);
        var availability = new FakePractitionerAvailabilityRepository();
        var unavailable = PractitionerAvailability.Create(actorId);
        unavailable.ReplaceRangesInWindow(newStart.AddHours(-1), newEnd.AddHours(1), [new TimeRange(newStart, newEnd)], newStart);
        availability.Add(unavailable);

        var handler = new UpdateScheduleSlotHandler(repo, halls, instructors, availability, new FakeDisciplineTaxonomyReader());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            // InstructorId left null: "leave the current assignment" — the bypass this test pins down.
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, newStart, newEnd, 5, "Hatha"),
                CancellationToken.None));

        Assert.Equal("schedule.practitioner_calendar_unavailable", ex.Message);
        var stored = await repo.FindAsync(slot.Id, Tenant, CancellationToken.None);
        Assert.Equal(originalStart, stored!.ScheduledRange.StartUtc);
    }

    [Fact]
    public async Task UpdateSlot_ReassignInstructor_NoOverlap_Succeeds()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var start = Now.AddDays(1);
        var end = start.AddHours(1);
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(start, end), 5, "Hatha", hall.Id);
        await repo.AddAsync(slot, CancellationToken.None);

        var actorId = new PlatformActorId(Guid.NewGuid());
        var instructors = new FakeStudioInstructorRepository();
        var instructor = StudioInstructor.Create(Tenant, "Olena Kovalenko");
        instructor.LinkActor(actorId);
        await instructors.AddAsync(instructor, CancellationToken.None);

        // Unavailable range does not overlap the slot's [start, end) — must not block the reassignment.
        var availability = new FakePractitionerAvailabilityRepository();
        var elsewhere = PractitionerAvailability.Create(actorId);
        elsewhere.ReplaceRangesInWindow(
            end.AddHours(2), end.AddHours(4), [new TimeRange(end.AddHours(2), end.AddHours(3))], start);
        availability.Add(elsewhere);

        var handler = new UpdateScheduleSlotHandler(repo, halls, instructors, availability, new FakeDisciplineTaxonomyReader());

        await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, start, end, 5, "Hatha", InstructorId: instructor.Id),
            CancellationToken.None);

        var stored = await repo.FindAsync(slot.Id, Tenant, CancellationToken.None);
        Assert.Equal(instructor.Id, stored!.InstructorId);
    }

    // #2093
    [Fact]
    public async Task UpdateSlot_WithUnknownDiscipline_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 5, "Hatha", Space);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new RejectingDisciplineTaxonomyReader());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, Now, Later, 5, Discipline: "Not A Real Discipline"),
                CancellationToken.None));

        Assert.Equal("schedule.discipline_unknown", ex.Message);
    }

    [Fact]
    public async Task UpdateSlot_NotFound_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new UpdateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(Tenant, ScheduleSlotId.New(), DefaultTitle, Now, Later, 5, "Hatha"),
                CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
    }

    [Fact]
    public async Task UpdateSlot_WrongTenant_NotFound()
    {
        var otherTenant = TenantId.New();
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 5, "Hatha", Space);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(otherTenant, slot.Id, DefaultTitle, Now, Later, 5, "Hatha"),
                CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
    }

    [Fact]
    public async Task UpdateSlot_CapacityExceedsHall_RerunsInvariantAndThrows()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 10);
        await halls.AddAsync(hall, CancellationToken.None);
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 5, "Hatha", Space);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, Now, Later, 11, "Hatha", HallId: hall.Id),
                CancellationToken.None));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
    }

    [Fact]
    public async Task UpdateSlot_UnknownHall_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 5, "Hatha", Space);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, Now, Later, 5, "Hatha", HallId: HallId.New()),
                CancellationToken.None));

        Assert.Equal("schedule.hall_not_found", ex.Message);
    }

    // ── EventType (#3330) ────────────────────────────────────────────────

    [Fact]
    public async Task CreateSlot_WithoutEventType_DefaultsToClass()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, "Hatha"), CancellationToken.None);

        Assert.Equal("Class", dto.EventType);
    }

    [Fact]
    public async Task CreateSlot_WithMasterclassEventType_PersistsIt()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, "Hatha", EventType: ScheduleEventType.Masterclass),
            CancellationToken.None);

        Assert.Equal("Masterclass", dto.EventType);
    }

    // Every occurrence CreateSlotSeriesHandler mints shares a RecurrenceGroupId, so it is always Series —
    // there is no caller-supplied EventType on CreateSlotSeriesCommand at all.
    [Fact]
    public async Task CreateSeries_GeneratedOccurrences_AreAllEventTypeSeries()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var result = await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, DefaultTitle, Now, Later, 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 3),
            CancellationToken.None);

        Assert.All(result, dto => Assert.Equal("Series", dto.EventType));
    }

    [Fact]
    public async Task UpdateSlot_ChangingEventType_PersistsIt()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 5, "Hatha", hall.Id);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, Now.AddDays(1), Now.AddDays(1).AddHours(1), 5, "Hatha", HallId: hall.Id, EventType: ScheduleEventType.Masterclass),
            CancellationToken.None);

        var stored = await repo.FindAsync(slot.Id, Tenant, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal(ScheduleEventType.Masterclass, stored.EventType);
    }

    // Null EventType (the default) means "leave the current type" — matching the InstructorId
    // convention, so an ordinary edit that doesn't touch the type field never resets it to Class.
    [Fact]
    public async Task UpdateSlot_WithoutEventType_LeavesStoredTypeUnchanged()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now.AddDays(1), Now.AddDays(1).AddHours(1)), 5, "Hatha", hall.Id,
            eventType: ScheduleEventType.Masterclass);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, "Retitled", Now.AddDays(1), Now.AddDays(1).AddHours(1), 5, "Hatha", HallId: hall.Id),
            CancellationToken.None);

        var stored = await repo.FindAsync(slot.Id, Tenant, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal(ScheduleEventType.Masterclass, stored.EventType);
    }

    // The exact thing #3330 exists to fix: a type chosen at create time must survive a
    // create → reopen-for-edit round trip, which the old CREATE-ONLY control could never prove.
    [Fact]
    public async Task EventType_SurvivesCreateThenReopenForEditRoundTrip()
    {
        var repo = new FakeScheduleSlotRepository();
        var createHandler = new CreateScheduleSlotHandler(repo, await SeededHallsAsync(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());
        var editHandler = new GetSlotForEditHandler(repo);

        var created = await createHandler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, "Hatha", EventType: ScheduleEventType.Masterclass),
            CancellationToken.None);

        var reopened = await editHandler.HandleAsync(
            new GetSlotForEditQuery(Tenant, new ScheduleSlotId(created.Id)), CancellationToken.None);

        Assert.NotNull(reopened);
        Assert.Equal("Masterclass", reopened.EventType);
    }

    // ── GetSlotForEditHandler (#2173) ────────────────────────────────────

    [Fact]
    public async Task GetSlotForEdit_ExistingSlot_ReturnsEditableFields()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 7, discipline: "Yin", hallId: Space, priceKopecks: 15000);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new GetSlotForEditHandler(repo);

        var dto = await handler.HandleAsync(new GetSlotForEditQuery(Tenant, slot.Id), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal(DefaultTitle, dto.Title);
        Assert.Equal(7, dto.Capacity);
        Assert.Equal("Yin", dto.Discipline);
        Assert.Equal(15000, dto.PriceKopecks);
    }

    [Fact]
    public async Task GetSlotForEdit_WrongTenant_ReturnsNull()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 5, "Hatha", Space);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new GetSlotForEditHandler(repo);

        var dto = await handler.HandleAsync(new GetSlotForEditQuery(TenantId.New(), slot.Id), CancellationToken.None);

        Assert.Null(dto);
    }

    // #6523 — the manage page's own load: an owning practitioner reopening their venue-less slot.
    [Fact]
    public async Task GetSlotForEdit_VenuelessSlot_OwningActor_ReturnsEditableFields()
    {
        var repo = new FakeScheduleSlotRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slot = ScheduleSlot.Create(null, DefaultTitle, new(Now, Later), 7, "Yin", null, location: "Park", priceKopecks: 15000, ownedBy: SlotOwner.Practitioner(actorId));
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new GetSlotForEditHandler(repo);

        var dto = await handler.HandleAsync(new GetSlotForEditQuery(TenantId: null, slot.Id, RequestingActorId: actorId), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal(DefaultTitle, dto.Title);
        Assert.Equal(15000, dto.PriceKopecks);
    }

    // Not the owner: collapses to the same null a missing slot returns (EditPlatformContentPage's own
    // precedent) — never a distinct "forbidden" the caller could use to enumerate other people's slots.
    [Fact]
    public async Task GetSlotForEdit_VenuelessSlot_WrongActor_ReturnsNull()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(null, DefaultTitle, new(Now, Later), 5, "Hatha", null, location: "Park", ownedBy: SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())));
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new GetSlotForEditHandler(repo);

        var dto = await handler.HandleAsync(new GetSlotForEditQuery(TenantId: null, slot.Id, RequestingActorId: new PlatformActorId(Guid.NewGuid())), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetSlotForEdit_VenuelessSlot_NoRequestingActor_ReturnsNull()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(null, DefaultTitle, new(Now, Later), 5, "Hatha", null, location: "Park", ownedBy: SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())));
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new GetSlotForEditHandler(repo);

        var dto = await handler.HandleAsync(new GetSlotForEditQuery(TenantId: null, slot.Id), CancellationToken.None);

        Assert.Null(dto);
    }

    // #11698 — a class a practitioner holds in a rented hall carries the studio as its venue: its owner reads it for editing as themselves, with the hall it rents named.
    [Fact]
    public async Task GetSlotForEdit_RentedClass_ItsOwner_ReadsItWithTheRentedHall()
    {
        var repo = new FakeScheduleSlotRepository();
        var owner = new PlatformActorId(Guid.NewGuid());
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 7, "Yin", Space, ownedBy: SlotOwner.Practitioner(owner));
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new GetSlotForEditHandler(repo);

        var dto = await handler.HandleAsync(new GetSlotForEditQuery(TenantId: null, slot.Id, RequestingActorId: owner), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal(Tenant.Value, dto.RentedStudioId);
        Assert.Equal(Space.Value, dto.RentedHallId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetSlotForEdit_TenantsClass_ByItselfOrByAStranger_IsNotAnsweredAsAPerson(bool rented)
    {
        var repo = new FakeScheduleSlotRepository();
        var owner = new PlatformActorId(Guid.NewGuid());
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 7, "Yin", Space, ownedBy: rented ? SlotOwner.Practitioner(owner) : null);
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new GetSlotForEditHandler(repo);

        // A stranger to a rented class, and anyone at all to the studio's own.
        var dto = await handler.HandleAsync(new GetSlotForEditQuery(TenantId: null, slot.Id, RequestingActorId: rented ? new PlatformActorId(Guid.NewGuid()) : owner), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetSlotForEdit_TheStudiosOwnClass_NamesNoRentedHall()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 7, "Yin", Space);
        await repo.AddAsync(slot, CancellationToken.None);

        var dto = await new GetSlotForEditHandler(repo).HandleAsync(new GetSlotForEditQuery(Tenant, slot.Id), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Null(dto.RentedStudioId);
        Assert.Null(dto.RentedHallId);
    }

    [Fact]
    public async Task GetSlotForEdit_ADraftThatPlansARentedHall_NamesIt()
    {
        var repo = new FakeScheduleSlotRepository();
        var owner = new PlatformActorId(Guid.NewGuid());
        var slot = ScheduleSlot.CreateDraft(null, DefaultTitle, SlotOwner.Practitioner(owner), new(Now, Later), 7, "Yin");
        slot.PlanLeasedHall(new PlannedLeasedHall(Tenant, Space));
        await repo.AddAsync(slot, CancellationToken.None);

        var dto = await new GetSlotForEditHandler(repo).HandleAsync(new GetSlotForEditQuery(TenantId: null, slot.Id, RequestingActorId: owner), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal(Tenant.Value, dto.RentedStudioId);
        Assert.Equal(Space.Value, dto.RentedHallId);
    }

    // ── GetTenantScheduleQueryHandler ────────────────────────────────────

    [Fact]
    public async Task GetTenantSchedule_ReturnsTenantScopedSlots()
    {
        var otherTenant = TenantId.New();
        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 3, "Hatha", Space), CancellationToken.None);
        await repo.AddAsync(ScheduleSlot.Create(Tenant, DefaultTitle, new(Now.AddHours(2), Later.AddHours(2)), 4, "Hatha", Space), CancellationToken.None);
        await repo.AddAsync(ScheduleSlot.Create(otherTenant, DefaultTitle, new(Now, Later), 2, "Hatha", Space), CancellationToken.None);

        var handler = new GetTenantScheduleQueryHandler(repo);
        var result = await handler.HandleAsync(new GetTenantScheduleQuery(Tenant, FlowOS.BuildingBlocks.Application.Pagination.PageRequest.Of(1, 100)), CancellationToken.None);

        Assert.Equal(2, result.Items.Count);
        Assert.All(result.Items, dto => Assert.Equal("Draft", dto.Status));
    }

    // #8129 — an edit that moves a term (time here, price there) raises ONE ClassTermsChanged through the real handler, however many aggregate calls it ran; an edit
    // that moves none raises nothing. Both halves in one place, so the absence is not just a handler that never reached ConcludeEdit.
    [Fact]
    public async Task UpdateSlot_ATimeAndPriceEdit_RaisesOneClassTermsChanged_AndATitleOnlyEditNone()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var slot = ScheduleSlot.Create(Tenant, "Original", new TimeRange(Now.AddDays(2), Now.AddDays(2).AddHours(1)), 10, "Hatha", hall.Id, priceKopecks: 30000, hallCapacity: 20);
        slot.OpenBooking(silent: true);
        slot.ClearDomainEvents();
        await repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader());

        await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, "Original", Now.AddDays(2).AddHours(3), Now.AddDays(2).AddHours(4), 10, "Hatha", HallId: hall.Id, PriceKopecks: 50000),
            CancellationToken.None);

        var terms = Assert.Single(slot.DomainEvents.OfType<ClassTermsChanged>());
        Assert.Equal(ClassTermsChange.Time | ClassTermsChange.Price, terms.Changed);
        Assert.Equal(2, slot.DomainEvents.OfType<ScheduleUpdated>().Count());   // the old event DID fire twice: that is why this one exists

        slot.ClearDomainEvents();
        await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, "Retitled", Now.AddDays(2).AddHours(3), Now.AddDays(2).AddHours(4), 10, "Hatha", HallId: hall.Id, PriceKopecks: 50000),
            CancellationToken.None);

        Assert.NotEmpty(slot.DomainEvents.OfType<ScheduleUpdated>());
        Assert.Empty(slot.DomainEvents.OfType<ClassTermsChanged>());
    }

    // #12684 — the edit takes a new address for a class with no hall, and refuses one for a class in a hall.
    [Fact]
    public async Task UpdateSlot_ANewAddress_IsSaved_ForAClassWithNoHall()
    {
        var (repo, handler, slot, actor) = await OwnVenuelessClassAsync();

        await handler.HandleAsync(EditConfidential(slot, actor, null) with { Location = "New street 2" }, CancellationToken.None);

        Assert.Equal("New street 2", (await repo.FindByIdAsync(slot.Id, CancellationToken.None))!.Location);
    }

    [Fact]
    public async Task UpdateSlot_AnAddress_ForAClassInAHall_IsRefused()
    {
        var (_, handler, slot, _) = await OwnVenuelessClassAsync(studioOwned: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new UpdateScheduleSlotCommand(Tenant, slot.Id, DefaultTitle, Now.AddDays(1), Now.AddDays(1).AddHours(1), 5, HallId: slot.HallId, Discipline: "Yin", Location: "New street 2"),
            CancellationToken.None));

        Assert.Equal("schedule.slot_has_a_venue", ex.Message);
    }
}
