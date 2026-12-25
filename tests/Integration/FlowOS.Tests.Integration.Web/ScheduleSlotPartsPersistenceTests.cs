using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// DEC-229 item 3 / #7345 — the parts of a class are one jsonb list on the slot. Container-backed: the column, its default and the
/// <c>SlotPart</c> JSON shape (a record struct with a nullable struct id) only exist against real Postgres.
/// </summary>
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class ScheduleSlotPartsPersistenceTests : IAsyncLifetime
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Start = new DateTimeOffset(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_slot_parts_test_" + Guid.NewGuid().ToString("N");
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

    [Fact]
    public async Task TheParts_RoundTrip_InOrder_WithAndWithoutALeader()
    {
        var leader = StudioInstructorId.New();
        var slot = ScheduleSlot.Create(
            Tenant, "Практика", new TimeRange(Start, Start.AddMinutes(90)), 10, "yoga", HallId.New(), leader,
            parts: [new SlotPart(0, "yoga", leader, 60), new SlotPart(1, "breathwork", null, 30)]);

        await using (var write = new SchedulingDbContext(_options))
        {
            write.Set<ScheduleSlot>().Add(slot);
            await write.SaveChangesAsync();
        }

        await using var read = new SchedulingDbContext(_options);
        var loaded = await read.Set<ScheduleSlot>().SingleAsync(s => s.Id == slot.Id);

        Assert.Equal(slot.Parts, loaded.Parts);
        Assert.Equal(leader, loaded.Parts[0].LeaderId);
        Assert.Null(loaded.Parts[1].LeaderId);
    }

    // Every slot that existed before the column: the default is "no parts given", not a null the reader has to guess about.
    [Fact]
    public async Task ASlotCreatedWithNoParts_ReadsBackWithNone()
    {
        var slot = ScheduleSlot.Create(Tenant, "Практика", new TimeRange(Start, Start.AddHours(1)), 10, "yoga", HallId.New());

        await using (var write = new SchedulingDbContext(_options))
        {
            write.Set<ScheduleSlot>().Add(slot);
            await write.SaveChangesAsync();
        }

        await using var read = new SchedulingDbContext(_options);
        var loaded = await read.Set<ScheduleSlot>().SingleAsync(s => s.Id == slot.Id);

        Assert.Empty(loaded.Parts);
    }
}
