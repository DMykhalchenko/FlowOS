using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// DEC-384 item 3 / #7345 — a person is committed for the window of THEIR part. The windows are one row per led part, rewritten with the slot in one transaction, and
/// one exclusion constraint over them replaced the slot-level instructor constraint of ADR-0029. Container-backed: the constraint and the backfill SQL only exist in Postgres.
/// </summary>
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class SlotLeaderWindowsTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_leader_windows_test_" + Guid.NewGuid().ToString("N");
    private DbContextOptions<SchedulingDbContext> _options = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _options = new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_postgres.GetConnectionString(_databaseName)).Options;
        await using var ctx = new SchedulingDbContext(_options);
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed record WindowRow(Guid SlotId, int PartOrder, Guid InstructorId, DateTimeOffset StartUtc, DateTimeOffset EndUtc);

    private static ScheduleSlot Slot(TenantId? tenant, DateTimeOffset start, int minutes, StudioInstructorId? leader, IReadOnlyList<SlotPart>? parts = null, HallId? hall = null) =>
        ScheduleSlot.Create(
            tenant, "Практика", new TimeRange(start, start.AddMinutes(minutes)), 10, "yoga", tenant is null ? null : hall ?? HallId.New(), leader,
            location: tenant is null ? "Park" : null, ownedBy: tenant is null ? SlotOwner.Practitioner(PlatformActorId.New()) : null, parts: parts);

    private async Task SaveAsync(params ScheduleSlot[] slots)
    {
        await using var ctx = new SchedulingDbContext(_options);
        ctx.Set<ScheduleSlot>().AddRange(slots);
        await ctx.SaveChangesAsync();
    }

    private async Task<List<WindowRow>> WindowsAsync(Guid? slotId = null)
    {
        await using var ctx = new SchedulingDbContext(_options);
        return await ctx.Database.SqlQueryRaw<WindowRow>(
                """select slot_id as "SlotId", part_order as "PartOrder", instructor_id as "InstructorId", start_utc as "StartUtc", end_utc as "EndUtc" from scheduling.slot_leader_windows order by slot_id, part_order""")
            .ToListAsync()
            .ContinueWith(t => t.Result.Where(w => slotId is null || w.SlotId == slotId).ToList());
    }

    [Fact]
    public async Task AClassOfOnePart_IsOneRow_OverItsWholeTime()
    {
        var tenant = TenantId.New();
        var leader = StudioInstructorId.New();
        var slot = Slot(tenant, Start, 90, leader);

        await SaveAsync(slot);

        var row = Assert.Single(await WindowsAsync(slot.Id.Value));
        Assert.Equal((leader.Value, Start, Start.AddMinutes(90)), (row.InstructorId, row.StartUtc, row.EndUtc));
    }

    [Fact]
    public async Task APartedClass_IsOneRowPerLedPart_OverThatPartsWindow_AndNoneForAPartWithNoLeader()
    {
        var tenant = TenantId.New();
        var first = StudioInstructorId.New();
        var third = StudioInstructorId.New();
        var slot = Slot(
            tenant, Start, 90, first,
            [new SlotPart(0, "yoga", first, 30), new SlotPart(1, "breathwork", null, 20), new SlotPart(2, "yoga", third, 40)]);

        await SaveAsync(slot);

        var rows = await WindowsAsync(slot.Id.Value);
        Assert.Equal(
            [(0, first.Value, Start, Start.AddMinutes(30)), (2, third.Value, Start.AddMinutes(50), Start.AddMinutes(90))],
            rows.Select(r => (r.PartOrder, r.InstructorId, r.StartUtc, r.EndUtc)));
    }

    // The owner's rule: someone who leads only the last half hour of one class is free for the first hour of another.
    [Fact]
    public async Task APerson_LeadingOnlyALaterPart_IsFreeBeforeIt_AndHeldInsideIt()
    {
        var tenant = TenantId.New();
        var person = StudioInstructorId.New();
        var other = StudioInstructorId.New();
        var parted = Slot(tenant, Start, 90, other, [new SlotPart(0, "yoga", other, 60), new SlotPart(1, "breathwork", person, 30)]);
        await SaveAsync(parted);

        // The same person, a class over the first hour: free (their part only starts at +60).
        await SaveAsync(Slot(tenant, Start, 60, person));

        // The same person, a class over the last half hour: held by their own part.
        var refused = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(Slot(tenant, Start.AddMinutes(60), 30, person)));
        Assert.Equal(ScheduleSlotRepository.InstructorWindowNoOverlapConstraint, Assert.IsType<PostgresException>(refused.InnerException).ConstraintName);
    }

    // CONTROL — the constraint is there and fires for the plain case too, and an abutting window (end == next start) is not an overlap.
    [Fact]
    public async Task ATwoClassesOverlap_ForOnePerson_IsRefused_ButAbuttingOnesAreNot()
    {
        var tenant = TenantId.New();
        var person = StudioInstructorId.New();
        await SaveAsync(Slot(tenant, Start, 60, person));

        await SaveAsync(Slot(tenant, Start.AddMinutes(60), 60, person));

        var refused = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(Slot(tenant, Start.AddMinutes(30), 60, person)));
        Assert.Equal(ScheduleSlotRepository.InstructorWindowNoOverlapConstraint, Assert.IsType<PostgresException>(refused.InnerException).ConstraintName);
    }

    [Fact]
    public async Task ACancelledClass_FreesItsLeader()
    {
        var tenant = TenantId.New();
        var person = StudioInstructorId.New();
        var slot = Slot(tenant, Start, 60, person);
        await SaveAsync(slot);

        await using (var ctx = new SchedulingDbContext(_options))
        {
            var loaded = await ctx.Set<ScheduleSlot>().SingleAsync(s => s.Id == slot.Id);
            loaded.Cancel("host.cancelled", Start.AddDays(-1));
            await ctx.SaveChangesAsync();
        }

        Assert.Empty(await WindowsAsync(slot.Id.Value));
        await SaveAsync(Slot(tenant, Start, 60, person));
    }

    [Fact]
    public async Task AMoveOfTheClass_MovesTheWindows()
    {
        var tenant = TenantId.New();
        var person = StudioInstructorId.New();
        var slot = Slot(tenant, Start, 60, person);
        await SaveAsync(slot);

        await using (var ctx = new SchedulingDbContext(_options))
        {
            var loaded = await ctx.Set<ScheduleSlot>().SingleAsync(s => s.Id == slot.Id);
            loaded.UpdateTimeRange(new TimeRange(Start.AddDays(1), Start.AddDays(1).AddMinutes(60)), Start.AddDays(-1));
            await ctx.SaveChangesAsync();
        }

        var row = Assert.Single(await WindowsAsync(slot.Id.Value));
        Assert.Equal(Start.AddDays(1), row.StartUtc);
    }

    // #8928 — one scoped context saves the same class twice (a create, then a change before the scope ends): the windows of the first save are still
    // tracked, and the second save must replace them, not add an instance with the same key beside them.
    [Fact]
    public async Task AClass_SavedTwiceInOneContext_RewritesItsWindows()
    {
        var tenant = TenantId.New();
        var slot = Slot(tenant, Start, 60, StudioInstructorId.New());

        await using (var ctx = new SchedulingDbContext(_options))
        {
            ctx.Set<ScheduleSlot>().Add(slot);
            await ctx.SaveChangesAsync();

            slot.UpdateTimeRange(new TimeRange(Start.AddDays(1), Start.AddDays(1).AddMinutes(60)), Start.AddDays(-1));
            await ctx.SaveChangesAsync();
        }

        var row = Assert.Single(await WindowsAsync(slot.Id.Value));
        Assert.Equal(Start.AddDays(1), row.StartUtc);
    }

    // A class with no studio (#4952) and a class with no leader conflict with nobody: no row.
    [Fact]
    public async Task AClassWithNoStudio_OrNoLeader_HasNoRow()
    {
        var studioless = Slot(null, Start, 60, null);
        var leaderless = Slot(TenantId.New(), Start, 60, null);

        await SaveAsync(studioless, leaderless);

        Assert.Empty(await WindowsAsync(studioless.Id.Value));
        Assert.Empty(await WindowsAsync(leaderless.Id.Value));
    }

    // The migration's backfill and the projection must write the SAME rows for the same slots, or an old slot and a new one would hold a person differently.
    [Fact]
    public async Task TheBackfillSql_WritesTheSameRows_AsTheProjectionDoes()
    {
        var tenant = TenantId.New();
        var a = StudioInstructorId.New();
        var b = StudioInstructorId.New();
        await SaveAsync(
            Slot(tenant, Start, 60, a),
            Slot(tenant, Start.AddDays(1), 90, a, [new SlotPart(0, "yoga", a, 30), new SlotPart(1, "breathwork", null, 20), new SlotPart(2, "yoga", b, 40)]),
            Slot(tenant, Start.AddDays(2), 60, null),
            Slot(null, Start.AddDays(3), 60, null));
        var projected = await WindowsAsync();
        Assert.Equal(3, projected.Count);

        await using (var ctx = new SchedulingDbContext(_options))
        {
            await ctx.Database.ExecuteSqlRawAsync("delete from scheduling.slot_leader_windows");
            await ctx.Database.ExecuteSqlRawAsync(AddSlotLeaderWindows.BackfillSql);
        }

        Assert.Equal(projected, await WindowsAsync());
    }

    // The guard's EARLY read goes through the repository's LINQ, not through the constraint: it must TRANSLATE (the first version compared `w.SlotId == s.Id.Value`, which EF
    // cannot, and every create of a class with a leader failed on it) and it must answer by the person's windows, not the class's whole time.
    [Fact]
    public async Task TheEarlyRead_AnswersByTheWindowOfAPart_NotByTheWholeClass()
    {
        var tenant = TenantId.New();
        var person = StudioInstructorId.New();
        var other = StudioInstructorId.New();
        var parted = Slot(tenant, Start, 90, other, [new SlotPart(0, "yoga", other, 60), new SlotPart(1, "breathwork", person, 30)]);
        await SaveAsync(parted);

        await using var ctx = new SchedulingDbContext(_options);
        var repository = new ScheduleSlotRepository(ctx);

        async Task<int> HeldAsync(DateTimeOffset from, DateTimeOffset to, StudioInstructorId who)
            => (await repository.GetOverlappingAsync(tenant, from, to, hallId: null, who, excludeSlotId: null, CancellationToken.None)).Count;

        // The person leads only the last 30 minutes: the first hour is free, the last half hour and any range touching it is held.
        Assert.Equal(0, await HeldAsync(Start, Start.AddMinutes(60), person));
        Assert.Equal(1, await HeldAsync(Start.AddMinutes(60), Start.AddMinutes(90), person));
        Assert.Equal(1, await HeldAsync(Start.AddMinutes(45), Start.AddMinutes(75), person));
        // The leader of part 0 is held for the first hour only.
        Assert.Equal(1, await HeldAsync(Start, Start.AddMinutes(30), other));
        Assert.Equal(0, await HeldAsync(Start.AddMinutes(60), Start.AddMinutes(90), other));
        // Nobody else, and nobody in another studio.
        Assert.Equal(0, await HeldAsync(Start, Start.AddMinutes(90), StudioInstructorId.New()));
        Assert.Empty(await repository.GetOverlappingAsync(TenantId.New(), Start, Start.AddMinutes(90), null, person, null, CancellationToken.None));
    }
}
