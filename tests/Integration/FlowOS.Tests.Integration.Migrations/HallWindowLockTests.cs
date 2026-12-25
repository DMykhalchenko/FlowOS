using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// ADR-0029 / #8799 — a hall rental (Leasing) and a class (Scheduling) are two tables of two modules, so no constraint can hold the
// pair. Both sides take ONE advisory lock (BuildingBlocks HallWindowLock) before they read the overlaps; this proves the two modules'
// contexts really exclude each other on the same hall, and only on that hall. Real server on purpose: advisory locks have no
// in-memory equivalent.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class HallWindowLockTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan NotBlocked = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StillWaiting = TimeSpan.FromMilliseconds(1500);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_hall_window_lock_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private SchedulingDbContext SchedulingContext() =>
        new(new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_connectionString).Options);

    private LeasingDbContext LeasingContext() =>
        new(new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options);

    private static async Task<bool> CompletesWithinAsync(Task task, TimeSpan limit)
    {
        using var timer = new CancellationTokenSource();
        var first = await Task.WhenAny(task, Task.Delay(limit, timer.Token));
        await timer.CancelAsync();
        return first == task;
    }

    [Fact]
    public async Task AClassWaitsWhileALeasingDecisionHoldsTheHall_AndGoesOnceItCommits()
    {
        var tenant = TenantId.New();
        var hall = Guid.NewGuid();

        await using var leasing = LeasingContext();
        var rentals = new HallRentalRequestRepository(leasing);
        await rentals.LockHallAsync(tenant, hall, CancellationToken.None);

        await using var scheduling = SchedulingContext();
        var slots = new ScheduleSlotRepository(scheduling);
        var classSide = slots.LockHallWindowAsync(tenant, new HallId(hall), CancellationToken.None);

        Assert.False(await CompletesWithinAsync(classSide, StillWaiting), "the class took the hall while a rental decision held it");

        await rentals.SaveChangesAsync(CancellationToken.None);

        Assert.True(await CompletesWithinAsync(classSide, NotBlocked), "the class never got the hall after the rental committed");
        await slots.SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ARentalDecisionWaitsWhileAClassHoldsTheHall()
    {
        var tenant = TenantId.New();
        var hall = Guid.NewGuid();

        await using var scheduling = SchedulingContext();
        var slots = new ScheduleSlotRepository(scheduling);
        await slots.LockHallWindowAsync(tenant, new HallId(hall), CancellationToken.None);

        await using var leasing = LeasingContext();
        var rentals = new HallRentalRequestRepository(leasing);
        var rentalSide = rentals.LockHallAsync(tenant, hall, CancellationToken.None);

        Assert.False(await CompletesWithinAsync(rentalSide, StillWaiting), "the rental took the hall while a class held it");

        await slots.SaveChangesAsync(CancellationToken.None);

        Assert.True(await CompletesWithinAsync(rentalSide, NotBlocked), "the rental never got the hall after the class committed");
        await rentals.SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task AnotherHall_AndAnotherStudio_AreNotBlocked()
    {
        var tenant = TenantId.New();
        var hall = Guid.NewGuid();

        await using var leasing = LeasingContext();
        var rentals = new HallRentalRequestRepository(leasing);
        await rentals.LockHallAsync(tenant, hall, CancellationToken.None);

        await using var scheduling = SchedulingContext();
        var slots = new ScheduleSlotRepository(scheduling);
        var otherHall = slots.LockHallWindowAsync(tenant, new HallId(Guid.NewGuid()), CancellationToken.None);
        Assert.True(await CompletesWithinAsync(otherHall, NotBlocked), "a different hall of the same studio was blocked");

        await using var scheduling2 = SchedulingContext();
        var otherStudio = new ScheduleSlotRepository(scheduling2).LockHallWindowAsync(TenantId.New(), new HallId(hall), CancellationToken.None);
        Assert.True(await CompletesWithinAsync(otherStudio, NotBlocked), "the same hall id of another studio was blocked");

        await rentals.SaveChangesAsync(CancellationToken.None);
    }

    // flowos-ops#2731 — a unit of work that fails before it saves used to leave the lock's transaction open on the scoped context, and the
    // next BeginTransaction on it threw «already in a transaction» (it took a staging start-up down in a loop).
    [Fact]
    public async Task ReleasingTheLock_EndsTheTransactionItOpened_SoTheContextCanBeginAnother()
    {
        await using var scheduling = SchedulingContext();
        var slots = new ScheduleSlotRepository(scheduling);
        await slots.LockHallWindowAsync(TenantId.New(), new HallId(Guid.NewGuid()), CancellationToken.None);
        Assert.NotNull(scheduling.Database.CurrentTransaction);

        await slots.ReleaseHallWindowLockAsync(CancellationToken.None);

        Assert.Null(scheduling.Database.CurrentTransaction);
        await using var next = await scheduling.Database.BeginTransactionAsync();
    }

    [Fact]
    public async Task ReleasingWhenNoLockWasTaken_IsANoOp()
    {
        await using var scheduling = SchedulingContext();
        await using var held = await scheduling.Database.BeginTransactionAsync();
        var slots = new ScheduleSlotRepository(scheduling);

        await slots.ReleaseHallWindowLockAsync(CancellationToken.None);

        Assert.Equal(held.TransactionId, scheduling.Database.CurrentTransaction!.TransactionId);
    }

    // #10203 — the Leasing twin: a decision refused before it saves must hand back the transaction the hall lock opened.
    [Fact]
    public async Task ReleasingTheRentalLock_EndsTheTransactionItOpened_SoTheContextCanBeginAnother()
    {
        await using var leasing = LeasingContext();
        var rentals = new HallRentalRequestRepository(leasing);
        await rentals.LockHallAsync(TenantId.New(), Guid.NewGuid(), CancellationToken.None);
        Assert.NotNull(leasing.Database.CurrentTransaction);

        await rentals.ReleaseHallLockAsync(CancellationToken.None);

        Assert.Null(leasing.Database.CurrentTransaction);
        await using var next = await leasing.Database.BeginTransactionAsync();
    }

    [Fact]
    public async Task ReleasingTheRentalLockWhenNoneWasTaken_IsANoOp()
    {
        await using var leasing = LeasingContext();
        await using var held = await leasing.Database.BeginTransactionAsync();
        var rentals = new HallRentalRequestRepository(leasing);

        await rentals.ReleaseHallLockAsync(CancellationToken.None);

        Assert.Equal(held.TransactionId, leasing.Database.CurrentTransaction!.TransactionId);
    }
}
