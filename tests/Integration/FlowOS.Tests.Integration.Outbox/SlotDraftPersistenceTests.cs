using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #7306 — the wizard's «Чернетка» against a REAL database, because three things cannot be seen anywhere else: that the
// migration really makes start/end/capacity nullable (the nullable complex property round-trips as two NULL columns),
// that the repository's window predicates still translate with the nullable range and leave a timeless draft out, and
// that the outbox hears nothing of a draft until it is opened — then ScheduleCreated once, with the real facts.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class SlotDraftPersistenceTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private readonly TenantId _tenant = new(Guid.NewGuid());

    public SlotDraftPersistenceTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    // The handler as the container builds it: hall, taxonomy and the quota query all supplied (a draft fails closed without).
    private static OpenSlotForBookingHandler Opener(SchedulingDbContext db) =>
        new(new ScheduleSlotRepository(db), new HallRepository(db), new EveryDisciplineIsKnown(), new NoOnlineClasses(), leases: new LeasedHostGrantRepository(db));

    private sealed class EveryDisciplineIsKnown : FlowOS.BuildingBlocks.Domain.Taxonomy.IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "Wood";
            return !string.IsNullOrWhiteSpace(disciplineName);
        }

        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> GetAll() => [];
    }

    // A plan with no online classes at all (limit 0): the old «online is Pro-only» for a test that wants nothing online to open.
    private sealed class NoOnlineClasses : FlowOS.BuildingBlocks.Application.Entitlements.IPlanQuotaQuery
    {
        public int? NewStudioLimit(FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind) => 0;

        public Task<int?> LimitAsync(TenantId tenant, FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult<int?>(0);
        public Task<int?> LimitAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, FlowOS.BuildingBlocks.Application.Entitlements.QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult<int?>(0);
    }

    private async Task<ScheduleSlotId> CreateTimelessDraftAsync(string title = "Чернетка")
    {
        await using var scheduling = Scheduling();
        var hall = Hall.Create(_tenant, "Велика зала", 20);
        scheduling.Halls.Add(hall);
        await scheduling.SaveChangesAsync();

        return await new CreateScheduleSlotDraftHandler(new ScheduleSlotRepository(scheduling), new HallRepository(scheduling))
            .HandleAsync(new CreateScheduleSlotDraftCommand(_tenant, title), CancellationToken.None);
    }

    private async Task<List<OutboxMessage>> ScheduleCreatedRowsAsync()
    {
        await using var log = Log();
        return await log.Messages.AsNoTracking()
            .Where(m => m.TenantId == _tenant && m.EventType.EndsWith("ScheduleCreated"))
            .ToListAsync();
    }

    [Fact]
    public async Task ATimelessDraft_RoundTripsAsNullTimeAndCapacity_AndTheOutboxHearsNothing()
    {
        var id = await CreateTimelessDraftAsync();

        await using var read = Scheduling();
        var stored = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == id);

        Assert.Equal(ScheduleSlotStatus.Draft, stored.Status);
        Assert.Null(stored.TimeRange);
        Assert.Null(stored.Capacity);
        Assert.True(stored.CreationPending);
        Assert.Empty(await ScheduleCreatedRowsAsync());
    }

    // The control is the open slot: a window query that returned nothing at all would also "exclude" the draft.
    [Fact]
    public async Task AWindowQuery_ReturnsTheOpenClass_AndLeavesTheTimelessDraftOut()
    {
        var draftId = await CreateTimelessDraftAsync();
        ScheduleSlotId openId;
        await using (var seed = Scheduling())
        {
            var open = ScheduleSlot.Create(
                _tenant, "Відкрите", new TimeRange(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)),
                10, "Hatha", HallId.New());
            open.OpenBooking();
            seed.ScheduleSlots.Add(open);
            await seed.SaveChangesAsync();
            openId = open.Id;
        }

        await using var read = Scheduling();
        var found = await new ScheduleSlotRepository(read).GetInWindowAsync(
            _tenant, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(7), CancellationToken.None);

        Assert.Equal(openId, Assert.Single(found).Id);
        Assert.DoesNotContain(found, s => s.Id == draftId);
    }

    [Fact]
    public async Task CompletingAndOpeningTheDraft_AnnouncesItOnce_WithTheRealFacts()
    {
        var id = await CreateTimelessDraftAsync();
        var start = DateTimeOffset.UtcNow.AddDays(2);

        await using (var scheduling = Scheduling())
        {
            var hall = await scheduling.Halls.SingleAsync(h => h.TenantId == _tenant);
            var slot = await scheduling.ScheduleSlots.SingleAsync(s => s.Id == id);
            slot.UpdateDraftDetails("Ранкова практика", "Hatha", hall.Id, 12, 20_000);
            slot.UpdateTimeRange(new TimeRange(start, start.AddHours(1)), DateTimeOffset.UtcNow);
            await scheduling.SaveChangesAsync();
        }

        Assert.Empty(await ScheduleCreatedRowsAsync());

        await using (var scheduling = Scheduling())
        {
            await Opener(scheduling)
                .HandleAsync(new OpenSlotForBookingCommand(_tenant, id), CancellationToken.None);
        }

        var rows = await ScheduleCreatedRowsAsync();
        var row = Assert.Single(rows);
        using var payload = System.Text.Json.JsonDocument.Parse(row.Payload);
        Assert.Equal(12, payload.RootElement.GetProperty("Capacity").GetInt32());
        Assert.Equal("Ранкова практика", payload.RootElement.GetProperty("Title").GetString());
        Assert.Equal(start.ToUnixTimeSeconds(), payload.RootElement.GetProperty("StartUtc").GetDateTimeOffset().ToUnixTimeSeconds());

        await using var read = Scheduling();
        var stored = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, stored.Status);
        Assert.False(stored.CreationPending);
        Assert.NotNull(stored.TimeRange);
    }

    // #7905 / DEC-362 B-6 — a practitioner's draft has no studio: it is opened by its owner alone, through the real store, and a stranger changes nothing.
    [Fact]
    public async Task APractitionersVenuelessDraft_IsOpenedByItsOwner_AndByNobodyElse()
    {
        var teacher = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var start = DateTimeOffset.UtcNow.AddDays(5);
        ScheduleSlotId id;
        await using (var scheduling = Scheduling())
        {
            var draft = ScheduleSlot.CreateDraft(
                null, "Pop-up", SlotOwner.Practitioner(teacher), new TimeRange(start, start.AddHours(1)), 8, "Hatha");
            scheduling.ScheduleSlots.Add(draft);
            await scheduling.SaveChangesAsync();
            id = draft.Id;
        }

        await using (var scheduling = Scheduling())
        {
            var stranger = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Opener(scheduling).HandleAsync(
                    new OpenSlotForBookingCommand(null, id, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New()), CancellationToken.None));
            Assert.Equal("schedule.slot_not_found", stranger.Message);
        }

        // INV-SCH-020 — a draft is born without a place and a class with no studio cannot be opened without one: the owner gives it one first.
        await using (var scheduling = Scheduling())
        {
            var noPlace = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Opener(scheduling).HandleAsync(new OpenSlotForBookingCommand(null, id, teacher), CancellationToken.None));
            Assert.Equal("schedule.place_required", noPlace.Message);
        }

        await using (var scheduling = Scheduling())
            await new SetSlotPlaceHandler(new ScheduleSlotRepository(scheduling)).HandleAsync(new SetSlotPlaceCommand(id, teacher, "Park Shevchenko"), CancellationToken.None);

        await using (var scheduling = Scheduling())
            await Opener(scheduling).HandleAsync(new OpenSlotForBookingCommand(null, id, teacher), CancellationToken.None);

        await using var read = Scheduling();
        var stored = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, stored.Status);
        Assert.Null(stored.TenantId);
        Assert.Equal(SlotOwner.Practitioner(teacher), stored.Owner);
        Assert.Equal("Park Shevchenko", stored.Location);
    }

    // Capacity 30 in a 20-seat hall: the hall's capacity is only known to the open handler, which loads the hall.
    [Fact]
    public async Task OpeningADraftOverTheHallCapacity_IsRefused_AndStaysADraft()
    {
        var id = await CreateTimelessDraftAsync();
        var start = DateTimeOffset.UtcNow.AddDays(2);

        await using (var scheduling = Scheduling())
        {
            var hall = await scheduling.Halls.SingleAsync(h => h.TenantId == _tenant);
            var slot = await scheduling.ScheduleSlots.SingleAsync(s => s.Id == id);
            slot.UpdateDraftDetails("P", "Hatha", hall.Id, 30, null);
            slot.UpdateTimeRange(new TimeRange(start, start.AddHours(1)), DateTimeOffset.UtcNow);
            await scheduling.SaveChangesAsync();
        }

        await using var open = Scheduling();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Opener(open)
                .HandleAsync(new OpenSlotForBookingCommand(_tenant, id), CancellationToken.None));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
        Assert.Empty(await ScheduleCreatedRowsAsync());
    }

    // Create throws hall_not_found for a hall that is not the tenant's; a draft must not skip the check silently and
    // open over a capacity nobody compared (QA, review of #7306).
    [Fact]
    public async Task OpeningADraftWhoseHallIsNotTheTenants_IsRefused_AndStaysADraft()
    {
        var id = await CreateTimelessDraftAsync();
        var start = DateTimeOffset.UtcNow.AddDays(2);

        await using (var scheduling = Scheduling())
        {
            var slot = await scheduling.ScheduleSlots.SingleAsync(s => s.Id == id);
            slot.UpdateDraftDetails("P", "Hatha", HallId.New(), 10, null);
            slot.UpdateTimeRange(new TimeRange(start, start.AddHours(1)), DateTimeOffset.UtcNow);
            await scheduling.SaveChangesAsync();
        }

        await using var open = Scheduling();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Opener(open)
                .HandleAsync(new OpenSlotForBookingCommand(_tenant, id), CancellationToken.None));

        Assert.Equal("schedule.hall_not_found", ex.Message);
        Assert.Empty(await ScheduleCreatedRowsAsync());
    }

    // #7907 + #7906 / DEC-362 B-5, B-6 — the whole chain through the real store: a practitioner's draft is born with no studio, is placed in a hall
    // of a studio they hold a live grant for (the studio becomes the VENUE, the person stays the OWNER), and is then opened by the person alone. What
    // only a database shows: the venue tenant of a slot that had none is written, the outbox hears nothing of the draft until it opens, and
    // ScheduleCreated then carries the STUDIO as its tenant — not the null the draft was born with.
    [Fact]
    public async Task ADraftPlacedInALeasedHall_IsOpenedByItsPractitioner_AndAnnouncedUnderTheStudio()
    {
        var teacher = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var start = DateTimeOffset.UtcNow.AddDays(5);
        HallId hallId;
        ScheduleSlotId id;
        await using (var scheduling = Scheduling())
        {
            var hall = Hall.Create(_tenant, "Камерний зал", 12);
            var draft = ScheduleSlot.CreateDraft(
                null, "Pop-up", SlotOwner.Practitioner(teacher), new TimeRange(start, start.AddHours(1)), 8, "Hatha");
            scheduling.Halls.Add(hall);
            scheduling.ScheduleSlots.Add(draft);
            scheduling.LeasedHostGrants.Add(LeasedHostGrant.Project(
                Guid.NewGuid(), _tenant, teacher, hall.Id, 0, start.AddHours(-1), start.AddHours(3), DateTimeOffset.UtcNow));
            await scheduling.SaveChangesAsync();
            hallId = hall.Id;
            id = draft.Id;
        }

        await using (var scheduling = Scheduling())
        {
            var placed = await new PlaceDraftInLeasedHallHandler(
                    new ScheduleSlotRepository(scheduling), new HallRepository(scheduling), new LeasedHostGrantRepository(scheduling))
                .HandleAsync(new PlaceDraftInLeasedHallCommand(id, teacher, _tenant, hallId), CancellationToken.None);
            Assert.Equal("Draft", placed.Status);
        }

        await using (var read = Scheduling())
        {
            var stored = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == id);
            Assert.Equal(_tenant, stored.TenantId);
            Assert.Equal(hallId, stored.HallId);
            Assert.Equal(SlotOwner.Practitioner(teacher), stored.Owner);
            Assert.Equal(ScheduleSlotStatus.Draft, stored.Status);
        }

        Assert.Empty(await ScheduleCreatedRowsAsync());

        await using (var scheduling = Scheduling())
            await Opener(scheduling).HandleAsync(new OpenSlotForBookingCommand(null, id, teacher), CancellationToken.None);

        var row = Assert.Single(await ScheduleCreatedRowsAsync());
        Assert.Equal(_tenant, row.TenantId);
        await using var after = Scheduling();
        var opened = await after.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, opened.Status);
        Assert.Equal(SlotOwner.Practitioner(teacher), opened.Owner);
    }

    // #11695 — the planned hall survives the database, and opening the class in a NEW scope takes it: the venue is written and ScheduleCreated carries the studio.
    [Fact]
    public async Task ADraftThatPlannedALeasedHall_IsStored_AndTakesTheHallWhenOpened()
    {
        var teacher = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var start = new DateTimeOffset(2099, 5, 4, 10, 0, 0, TimeSpan.Zero);
        HallId hallId;
        ScheduleSlotId id;
        await using (var scheduling = Scheduling())
        {
            var hall = Hall.Create(_tenant, "Камерний зал", 12);
            var draft = ScheduleSlot.CreateDraft(
                null, "Pop-up", SlotOwner.Practitioner(teacher), new TimeRange(start, start.AddHours(1)), 8, "Hatha");
            draft.PlanLeasedHall(new PlannedLeasedHall(_tenant, hall.Id));
            scheduling.Halls.Add(hall);
            scheduling.ScheduleSlots.Add(draft);
            scheduling.LeasedHostGrants.Add(LeasedHostGrant.Project(
                Guid.NewGuid(), _tenant, teacher, hall.Id, 0, start.AddHours(-1), start.AddHours(3), start.AddDays(-10)));
            await scheduling.SaveChangesAsync();
            hallId = hall.Id;
            id = draft.Id;
        }

        await using (var read = Scheduling())
        {
            var stored = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == id);
            Assert.Null(stored.TenantId);
            Assert.Equal(new PlannedLeasedHall(_tenant, hallId), stored.PlannedLeasedHall);
        }

        await using (var scheduling = Scheduling())
            await Opener(scheduling).HandleAsync(new OpenSlotForBookingCommand(null, id, teacher), CancellationToken.None);

        var row = Assert.Single(await ScheduleCreatedRowsAsync());
        Assert.Equal(_tenant, row.TenantId);
        await using var after = Scheduling();
        var opened = await after.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.Equal(_tenant, opened.TenantId);
        Assert.Equal(hallId, opened.HallId);
        Assert.Null(opened.PlannedLeasedHall);
    }

    // #11698 (D52-X46) — against the real queries: the renter moves their class inside the rental and cancels it; a move past the rental changes nothing.
    [Fact]
    public async Task ARentedClass_IsMovedInsideTheRental_AndCancelled_ByItsOwner()
    {
        var teacher = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var start = new DateTimeOffset(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);
        ScheduleSlotId id;
        await using (var scheduling = Scheduling())
        {
            var hall = Hall.Create(_tenant, "Камерний зал", 12);
            var draft = ScheduleSlot.CreateDraft(
                null, "Pop-up", SlotOwner.Practitioner(teacher), new TimeRange(start, start.AddHours(1)), 8, "Hatha");
            draft.PlaceInLeasedHall(_tenant, hall.Id);
            draft.OpenBooking(hallCapacity: hall.Capacity, location: hall.Name, nowUtc: start.AddDays(-3));
            scheduling.Halls.Add(hall);
            scheduling.ScheduleSlots.Add(draft);
            scheduling.LeasedHostGrants.Add(LeasedHostGrant.Project(
                Guid.NewGuid(), _tenant, teacher, hall.Id, 0, start.AddHours(-1), start.AddHours(5), start.AddDays(-10)));
            await scheduling.SaveChangesAsync();
            id = draft.Id;
        }

        UpdateScheduleSlotCommand MoveTo(DateTimeOffset to) =>
            new(null, id, "Pop-up", to, to.AddHours(1), 8, "Hatha", RequestingActorId: teacher);

        await using (var scheduling = Scheduling())
            await Editor(scheduling).HandleAsync(MoveTo(start.AddHours(2)), CancellationToken.None);

        await using (var scheduling = Scheduling())
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Editor(scheduling).HandleAsync(MoveTo(start.AddHours(6)), CancellationToken.None));
            Assert.Equal("schedule.no_lease_for_hall", refused.Message);
        }

        await using (var scheduling = Scheduling())
            await new CancelSlotHandler(new ScheduleSlotRepository(scheduling))
                .HandleAsync(new CancelSlotCommand(null, id, "host.cancelled", teacher), CancellationToken.None);

        await using var read = Scheduling();
        var stored = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.Equal(start.AddHours(2), stored.ScheduledRange.StartUtc);
        Assert.Equal(ScheduleSlotStatus.Cancelled, stored.Status);
        Assert.Equal(_tenant, stored.TenantId);
        Assert.Single(await read.LeasedHostGrants.AsNoTracking().Where(g => g.GranteeActorId == teacher && g.EndedAtUtc == null).ToListAsync());
    }

    private static UpdateScheduleSlotHandler Editor(SchedulingDbContext db) =>
        new(new ScheduleSlotRepository(db), new HallRepository(db), new StudioInstructorRepository(db), NSubstitute.Substitute.For<FlowOS.Modules.Scheduling.Application.Queries.IPractitionerAvailabilityRepository>(),
            new EveryDisciplineIsKnown(), leases: new LeasedHostGrantRepository(db));

    // The control: the same draft with NO grant is not placed, and the store is left exactly as it was.
    [Fact]
    public async Task ADraftWithNoLeaseForTheHall_IsNotPlaced_AndTheStoreIsUnchanged()
    {
        var teacher = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var start = DateTimeOffset.UtcNow.AddDays(5);
        HallId hallId;
        ScheduleSlotId id;
        await using (var scheduling = Scheduling())
        {
            var hall = Hall.Create(_tenant, "Камерний зал", 12);
            var draft = ScheduleSlot.CreateDraft(
                null, "Pop-up", SlotOwner.Practitioner(teacher), new TimeRange(start, start.AddHours(1)), 8, "Hatha");
            scheduling.Halls.Add(hall);
            scheduling.ScheduleSlots.Add(draft);
            await scheduling.SaveChangesAsync();
            hallId = hall.Id;
            id = draft.Id;
        }

        await using (var scheduling = Scheduling())
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new PlaceDraftInLeasedHallHandler(
                        new ScheduleSlotRepository(scheduling), new HallRepository(scheduling), new LeasedHostGrantRepository(scheduling))
                    .HandleAsync(new PlaceDraftInLeasedHallCommand(id, teacher, _tenant, hallId), CancellationToken.None));
            Assert.Equal("schedule.no_lease_for_hall", refused.Message);
        }

        await using var read = Scheduling();
        var stored = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.Null(stored.TenantId);
        Assert.Null(stored.HallId);
    }
}
