// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>
/// DEC-377 / #8294 — the person · occurrence read model against a real database: the migration, the composite key, the start
/// read from the slot's own complex-property column, and the emptiness probe's non-zero control.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PersonOccurrenceRelationPersistenceTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly TenantId _tenant = TenantId.New();

    public PersonOccurrenceRelationPersistenceTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private async Task<(ScheduleSlot Slot, DateTimeOffset Start)> ASlotAsync()
    {
        var start = new DateTimeOffset(2026, 10, 25, 9, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.CreateHistoricalFixture(_tenant, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New());
        await using var db = Db();
        db.ScheduleSlots.Add(slot);
        await db.SaveChangesAsync();
        return (slot, start);
    }

    private static OccurrenceRelationHandler Handler(SchedulingDbContext db) =>
        new(new PersonOccurrenceRelationRepository(db), new ScheduleSlotRepository(db), new StudioInstructorRepository(db), TimeProvider.System);

    private static async Task SetAsync(SchedulingDbContext db, PlatformActorId actor, ScheduleSlotId slot, OccurrenceRelationFlags flag) =>
        await Handler(db)
            .HandleAsync(new SetOccurrenceRelationCommand(actor, slot, flag), CancellationToken.None);

    [Fact]
    public async Task ASetRelation_IsStoredWithTheStartReadFromTheSlot_AndTwoFlagsShareOneRow()
    {
        var (slot, start) = await ASlotAsync();
        var person = PlatformActorId.New();

        await using (var db = Db())
        {
            await SetAsync(db, person, slot.Id, OccurrenceRelationFlags.Leads);
            await SetAsync(db, person, slot.Id, OccurrenceRelationFlags.Booked);
        }

        await using var read = Db();
        var row = await read.PersonOccurrenceRelations.SingleAsync(r => r.ActorId == person);
        Assert.Equal((slot.Id, OccurrenceRelationFlags.Leads | OccurrenceRelationFlags.Booked, start), (row.SlotId, row.Flags, row.StartUtc));
    }

    [Fact]
    public async Task ARedelivery_AndARaceOnTheSamePair_LandOnTheOneRow()
    {
        var (slot, _) = await ASlotAsync();
        var person = PlatformActorId.New();
        await using (var first = Db())
            await SetAsync(first, person, slot.Id, OccurrenceRelationFlags.Booked);

        await using var second = Db();
        var duplicate = PersonOccurrenceRelation.Begin(person, slot.Id, OccurrenceRelationFlags.Booked, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        Assert.False(await new PersonOccurrenceRelationRepository(second).TryAddAsync(duplicate, CancellationToken.None));
        await SetAsync(second, person, slot.Id, OccurrenceRelationFlags.Booked);

        await using var read = Db();
        Assert.Equal(1, await read.PersonOccurrenceRelations.CountAsync(r => r.ActorId == person));
    }

    [Fact]
    public async Task ClearingTheLastFlag_DeletesTheRow_AndACancelledSlotClearsEveryone()
    {
        var (slot, _) = await ASlotAsync();
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        await using (var db = Db())
        {
            await SetAsync(db, teacher, slot.Id, OccurrenceRelationFlags.Leads);
            await SetAsync(db, student, slot.Id, OccurrenceRelationFlags.Booked);
        }

        await using (var db = Db())
        {
            var handler = Handler(db);
            await handler.HandleAsync(new ClearOccurrenceRelationCommand(student, slot.Id, OccurrenceRelationFlags.Booked), CancellationToken.None);
        }

        await using (var read = Db())
            Assert.Equal(teacher, (await read.PersonOccurrenceRelations.SingleAsync(r => r.SlotId == slot.Id)).ActorId);

        await using (var db = Db())
        {
            var handler = Handler(db);
            await handler.HandleAsync(new RemoveOccurrenceRelationsCommand(slot.Id), CancellationToken.None);
        }

        await using var after = Db();
        Assert.Empty(await after.PersonOccurrenceRelations.Where(r => r.SlotId == slot.Id).ToListAsync());
    }

    [Fact]
    public async Task AnUnknownSlot_WritesNothing()
    {
        var person = PlatformActorId.New();
        await using (var db = Db())
            await SetAsync(db, person, ScheduleSlotId.New(), OccurrenceRelationFlags.Booked);

        await using var read = Db();
        Assert.Empty(await read.PersonOccurrenceRelations.Where(r => r.ActorId == person).ToListAsync());
    }

    [Fact]
    public async Task TheEmptinessProbe_IsNonZeroForAPersonWithARow_AndZeroForOneWithout()
    {
        var (slot, _) = await ASlotAsync();
        var person = PlatformActorId.New();
        await using (var db = Db())
            await SetAsync(db, person, slot.Id, OccurrenceRelationFlags.Waitlisted);

        await using var read = Db();
        var probe = new PersonOccurrenceRelationEmptinessProbe(read);
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(person, default));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), default));
    }

    // The instructor lookup is an equality that has to translate to SQL (a Contains over the nullable value object does not, #6294), and
    // a draft or a cancelled class is nobody's — only a real database says whether the query runs at all.
    [Fact]
    public async Task TheLeadersOfAnInstructorsComingClasses_AreRereadFromTheDatabase_SkippingDraftsAndCancelledOnes()
    {
        var actor = PlatformActorId.New();
        var instructor = StudioInstructor.Create(_tenant, "Olena");
        instructor.LinkActor(actor);
        var start = DateTimeOffset.UtcNow.AddDays(3);
        // One instructor cannot hold two non-cancelled slots in overlapping windows (ex_schedule_slots_instructor_no_overlap, ADR-0029 / #8795), so the draft
        // takes the window after the published one; the cancelled slot is exempt from the constraint and shares the published window.
        ScheduleSlot Slot(string title, int hoursLater = 0) =>
            ScheduleSlot.CreateHistoricalFixture(_tenant, title, new TimeRange(start.AddHours(hoursLater), start.AddHours(hoursLater + 1)), 10, "Hatha", HallId.New(), instructor.Id);
        var published = Slot("published");
        published.OpenBooking();
        var draft = Slot("draft", hoursLater: 2);
        var cancelled = Slot("cancelled");
        cancelled.OpenBooking();
        cancelled.Cancel("test", DateTimeOffset.UtcNow);
        await using (var db = Db())
        {
            db.StudioInstructors.Add(instructor);
            db.ScheduleSlots.AddRange(published, draft, cancelled);
            await db.SaveChangesAsync();
        }

        await using (var db = Db())
            await Handler(db).HandleAsync(new SyncComingLeadersOfInstructorCommand(instructor.Id), CancellationToken.None);

        await using var read = Db();
        var row = await read.PersonOccurrenceRelations.SingleAsync(r => r.ActorId == actor);
        Assert.Equal((published.Id, OccurrenceRelationFlags.Leads), (row.SlotId, row.Flags));
    }

    // «Календар» reads by person and period: half-open, ordered by start, served by the (person, start) index.
    [Fact]
    public async Task TheRelationsOfAPerson_AreReadByPeriod_HalfOpen_InTheOrderOfTheirStart()
    {
        var person = PlatformActorId.New();
        var from = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        async Task<ScheduleSlotId> RelatedAsync(DateTimeOffset start)
        {
            var slot = ScheduleSlot.CreateHistoricalFixture(_tenant, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New());
            await using var db = Db();
            db.ScheduleSlots.Add(slot);
            await db.SaveChangesAsync();
            await SetAsync(db, person, slot.Id, OccurrenceRelationFlags.Booked);
            return slot.Id;
        }

        var later = await RelatedAsync(from.AddDays(3));
        var earlier = await RelatedAsync(from.AddDays(1));
        await RelatedAsync(from.AddDays(-1));
        await RelatedAsync(from.AddDays(7));

        await using var read = Db();
        var found = await new PersonOccurrenceRelationRepository(read).ListByActorAndPeriodAsync(person, from, from.AddDays(7), default);

        Assert.Equal([earlier, later], found.Select(r => r.SlotId));
    }
}
