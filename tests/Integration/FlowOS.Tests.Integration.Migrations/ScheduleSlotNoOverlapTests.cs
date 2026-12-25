using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// ADR-0029 / #8795 — SlotAvailabilityGuard reads the overlapping slots and then writes, so two concurrent creates both pass it and
// both insert. The exclusion constraints on schedule_slots are the floor. Runs against a real server on purpose: the constraint is
// btree_gist, which no in-memory provider has.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class ScheduleSlotNoOverlapTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    // Fixed instants, not the wall clock: a slot only has to start after "now", and 2099 always does.
    private static readonly DateTimeOffset Start = new(2099, 1, 5, 10, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_slot_no_overlap_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new SchedulingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<SchedulingDbContext> Options() =>
        new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_connectionString).Options;

    private static ScheduleSlot ASlot(TenantId tenant, HallId? hall, StudioInstructorId? instructor, DateTimeOffset start, int minutes = 60) =>
        ScheduleSlot.Create(tenant, "Class", new TimeRange(start, start.AddMinutes(minutes)), 10, "Yoga", hall, instructor);

    private async Task SaveAsync(ScheduleSlot slot)
    {
        await using var ctx = new SchedulingDbContext(Options());
        var repository = new ScheduleSlotRepository(ctx);
        await repository.AddAsync(slot, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task TwoSlotsOfOneHallThatOverlap_TheSecondIsRefusedAsHallUnavailable()
    {
        var tenant = TenantId.New();
        var hall = new HallId(Guid.NewGuid());
        await SaveAsync(ASlot(tenant, hall, null, Start));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => SaveAsync(ASlot(tenant, hall, null, Start.AddMinutes(30))));

        Assert.Equal(DomainErrorCodes.Schedule.HallUnavailable, refused.Message);
    }

    [Fact]
    public async Task TwoSlotsOfOneInstructorThatOverlap_TheSecondIsRefusedAsInstructorUnavailable()
    {
        var tenant = TenantId.New();
        var instructor = new StudioInstructorId(Guid.NewGuid());
        await SaveAsync(ASlot(tenant, new HallId(Guid.NewGuid()), instructor, Start));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => SaveAsync(ASlot(tenant, new HallId(Guid.NewGuid()), instructor, Start.AddMinutes(30))));

        Assert.Equal(DomainErrorCodes.Schedule.InstructorUnavailable, refused.Message);
    }

    [Fact]
    public async Task TwoWritersCreatingTheSameWindowAtOnce_LeaveExactlyOneSlot()
    {
        var tenant = TenantId.New();
        var hall = new HallId(Guid.NewGuid());

        async Task<Exception?> CreateAsync()
        {
            try
            {
                await SaveAsync(ASlot(tenant, hall, null, Start));
                return null;
            }
            catch (InvalidOperationException ex)
            {
                return ex;
            }
        }

        var outcomes = await Task.WhenAll(CreateAsync(), CreateAsync());

        var loser = Assert.Single(outcomes, o => o is not null);
        Assert.Equal(DomainErrorCodes.Schedule.HallUnavailable, loser!.Message);
        await using var check = new SchedulingDbContext(Options());
        Assert.Equal(1, await check.ScheduleSlots.CountAsync(s => s.TenantId == tenant));
    }

    [Fact]
    public async Task AbuttingWindows_AndAnotherTenantsHall_AndNoHall_DoNotConflict()
    {
        var tenant = TenantId.New();
        var hall = new HallId(Guid.NewGuid());
        await SaveAsync(ASlot(tenant, hall, null, Start));

        await SaveAsync(ASlot(tenant, hall, null, Start.AddMinutes(60)));
        await SaveAsync(ASlot(TenantId.New(), hall, null, Start));
        await SaveAsync(ASlot(tenant, null, null, Start));
        await SaveAsync(ASlot(tenant, null, null, Start));

        await using var check = new SchedulingDbContext(Options());
        Assert.Equal(5, await check.ScheduleSlots.CountAsync());
    }

    [Fact]
    public async Task ACancelledSlot_NoLongerBlocksItsWindow()
    {
        var tenant = TenantId.New();
        var hall = new HallId(Guid.NewGuid());
        var first = ASlot(tenant, hall, null, Start);
        await SaveAsync(first);

        await using (var ctx = new SchedulingDbContext(Options()))
        {
            var repository = new ScheduleSlotRepository(ctx);
            var loaded = await ctx.ScheduleSlots.SingleAsync(s => s.Id == first.Id);
            loaded.Cancel("test", Start.AddDays(-30));
            await repository.SaveChangesAsync(CancellationToken.None);
        }

        await SaveAsync(ASlot(tenant, hall, null, Start));
    }
}
