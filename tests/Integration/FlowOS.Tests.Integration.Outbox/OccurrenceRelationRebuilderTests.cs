// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>
/// DEC-377 / #8294 — the exact rebuild of the person · occurrence read model and its check, against a real database and the real
/// outbox rows the interceptor wrote: a check changes nothing and names the drift, a rebuild repairs it, and a rebuild during which a handler
/// failed is rolled back rather than leaving half a table.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class OccurrenceRelationRebuilderTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private readonly TenantId _tenant = TenantId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();

    public OccurrenceRelationRebuilderTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static OccurrenceRelationHandler Handler(SchedulingDbContext db) =>
        new(new PersonOccurrenceRelationRepository(db), new ScheduleSlotRepository(db), new StudioInstructorRepository(db), TimeProvider.System);

    private async Task<ScheduleSlot> ALedClassAsync()
    {
        var instructor = StudioInstructor.Create(_tenant, "Olena");
        instructor.LinkActor(_teacher);
        var start = DateTimeOffset.UtcNow.AddDays(4);
        var slot = ScheduleSlot.Create(_tenant, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New(), instructor.Id);
        slot.OpenBooking();
        await using var db = Scheduling();
        db.StudioInstructors.Add(instructor);
        db.ScheduleSlots.Add(slot);
        await db.SaveChangesAsync();
        return slot;
    }

    private async Task<OccurrenceRelationRebuildReport> RunAsync(bool commit, params IOccurrenceRelationEventHandler[] extra)
    {
        await using var db = Scheduling();
        await using var log = Log();
        var handlers = new List<IOutboxEventHandler>(extra) { new ScheduleCreatedOccurrenceRelationHandler(Handler(db)) };
        return await new OccurrenceRelationRebuilder(db, log, handlers, NullLogger<OccurrenceRelationRebuilder>.Instance).RunAsync(commit, default);
    }

    private async Task<List<PersonOccurrenceRelation>> RowsOfAsync(ScheduleSlotId slot)
    {
        await using var read = Scheduling();
        return await read.PersonOccurrenceRelations.AsNoTracking().Where(r => r.SlotId == slot).ToListAsync();
    }

    [Fact]
    public async Task ACheck_NamesTheMissingRows_AndChangesNothing_ARebuildBuildsThem()
    {
        var slot = await ALedClassAsync();

        var check = await RunAsync(commit: false);
        Assert.False(check.Committed);
        Assert.False(check.InSync);
        Assert.True(check.Missing >= 1);
        Assert.Empty(await RowsOfAsync(slot.Id));

        var rebuild = await RunAsync(commit: true);
        Assert.True(rebuild.Committed);
        var row = Assert.Single(await RowsOfAsync(slot.Id));
        Assert.Equal((_teacher, OccurrenceRelationFlags.Leads), (row.ActorId, row.Flags));

        var again = await RunAsync(commit: false);
        Assert.True(again.InSync);
    }

    [Fact]
    public async Task ARebuild_RemovesARowTheLogDoesNotSupport_AndTheCheckSaysSoFirst()
    {
        var slot = await ALedClassAsync();
        await RunAsync(commit: true);
        var stranger = PlatformActorId.New();
        await using (var db = Scheduling())
        {
            db.PersonOccurrenceRelations.Add(PersonOccurrenceRelation.Begin(stranger, slot.Id, OccurrenceRelationFlags.Booked, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        var check = await RunAsync(commit: false);
        Assert.True(check.Extra >= 1);
        Assert.Equal(2, (await RowsOfAsync(slot.Id)).Count);

        await RunAsync(commit: true);
        Assert.Equal(_teacher, Assert.Single(await RowsOfAsync(slot.Id)).ActorId);
    }

    [Fact]
    public async Task ARebuildDuringWhichAHandlerFailed_IsRolledBack_NotCommittedHalfBuilt()
    {
        var slot = await ALedClassAsync();
        await RunAsync(commit: true);
        var before = Assert.Single(await RowsOfAsync(slot.Id));

        var report = await RunAsync(commit: true, new ThrowingHandler());

        Assert.False(report.Committed);
        Assert.True(report.Failed >= 1);
        var after = Assert.Single(await RowsOfAsync(slot.Id));
        Assert.Equal((before.ActorId, before.Flags), (after.ActorId, after.Flags));
    }

    private sealed class ThrowingHandler : IOccurrenceRelationEventHandler
    {
        public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ScheduleCreated).FullName!;

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => throw new InvalidOperationException("test.handler_failed");
    }
}
