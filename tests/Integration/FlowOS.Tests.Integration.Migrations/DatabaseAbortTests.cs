using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// net11 D5 — with the EF 11 provider a deadlock (40P01) or serialization failure (40001) in SaveChanges arrives as a
// DbUpdateConcurrencyException, the type the repositories catch for «another writer won». On EF 10 it was a plain
// DbUpdateException inside a transient-failure InvalidOperationException. IsDatabaseAbort() is how a catch that tells the user a
// specific fact stays out of it, on either version. The deadlock is real: two transactions take the same two rows in opposite order.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class DatabaseAbortTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_database_abort_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var setup = Context();
        await setup.Database.EnsureCreatedAsync();
        setup.Rows.AddRange(new ProbeRow { Id = 1, Value = 0 }, new ProbeRow { Id = 2, Value = 0 });
        await setup.SaveChangesAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private ProbeContext Context() =>
        new(new DbContextOptionsBuilder<ProbeContext>().UseNpgsql(_connectionString).Options);

    private async Task<Exception?> TouchInOrderAsync(int first, int second, Barrier bothHoldTheirFirstRow)
    {
        await using var db = Context();
        await using var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            (await db.Rows.SingleAsync(r => r.Id == first)).Value++;
            await db.SaveChangesAsync();

            bothHoldTheirFirstRow.SignalAndWait(Patience);

            (await db.Rows.SingleAsync(r => r.Id == second)).Value++;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    [Fact]
    public async Task ADeadlockVictimInSaveChanges_IsADatabaseAbort()
    {
        using var barrier = new Barrier(2);
        var outcomes = await Task.WhenAll(
            Task.Run(() => TouchInOrderAsync(1, 2, barrier)),
            Task.Run(() => TouchInOrderAsync(2, 1, barrier)));

        var victims = outcomes.OfType<Exception>().ToList();
        var victim = Assert.Single(victims);
        Assert.True(victim.IsDatabaseAbort(), $"the deadlock victim was not recognised as a database abort: {victim.GetType().Name}");
        Assert.Single(outcomes, outcome => outcome is null);
    }

    [Fact]
    public async Task ARealLostRace_IsNotADatabaseAbort()
    {
        await using var first = Context();
        await using var second = Context();
        var staleOne = await first.Rows.SingleAsync(r => r.Id == 1);
        var staleTwo = await second.Rows.SingleAsync(r => r.Id == 1);

        staleOne.Value = 10;
        await first.SaveChangesAsync();

        staleTwo.Value = 20;
        var lost = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

        Assert.False(lost.IsDatabaseAbort());
    }

    private sealed class ProbeRow
    {
        public int Id { get; set; }

        public int Value { get; set; }

        public int Version { get; set; }
    }

    private sealed class ProbeContext(DbContextOptions<ProbeContext> options) : DbContext(options)
    {
        public DbSet<ProbeRow> Rows => Set<ProbeRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<ProbeRow>(row =>
            {
                row.ToTable("database_abort_probe");
                row.HasKey(r => r.Id);
                row.Property(r => r.Id).ValueGeneratedNever();
                row.Property(r => r.Value).IsConcurrencyToken();
                row.Ignore(r => r.Version);
            });
    }
}
