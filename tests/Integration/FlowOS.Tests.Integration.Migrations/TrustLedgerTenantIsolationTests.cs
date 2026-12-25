using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// Blueprint §7 / invariant 7 — the trust ledger is platform-scoped and read self-only: one actor's
// entries are never visible through another actor's ledger, and no balance is ever stored.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class TrustLedgerTenantIsolationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_trust_isolation_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PractitionerDbContext> Options() =>
        new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task Entries_AreIsolatedPerActor()
    {
        await using (var ctx = new PractitionerDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actorA = PlatformActorId.New();
        var actorB = PlatformActorId.New();
        var signaller = TrustSubjectRef.From(PlatformActorId.New());
        var other = TrustSubjectRef.From(PlatformActorId.New());

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var ledgerA = TrustLedger.Open(actorA);
            ledgerA.AppendActEntry(TrustActType.SessionCompleted, new TrustDelta(1m), TrustMultiplier.Neutral(),
                signaller, [signaller, other], new WeightConfigVersion("neutral-v1"));

            var ledgerB = TrustLedger.Open(actorB);

            ctx.TrustLedgers.Add(ledgerA);
            ctx.TrustLedgers.Add(ledgerB);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            // Reading actor B's ledger never surfaces actor A's entries.
            var loadedB = await ctx.TrustLedgers.Include("_entries").FirstAsync(l => l.ActorId == actorB);
            Assert.Empty(loadedB.Entries);

            var loadedA = await ctx.TrustLedgers.Include("_entries").FirstAsync(l => l.ActorId == actorA);
            Assert.Single(loadedA.Entries);
        }
    }

    [Fact]
    public async Task TrustLedger_HasNoStoredBalanceColumn()
    {
        await using var ctx = new PractitionerDbContext(Options());
        await ctx.Database.MigrateAsync();

        var connection = ctx.Database.GetDbConnection();
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText =
            "select column_name from information_schema.columns "
            + "where table_schema = 'practitioner' and table_name = 'trust_ledgers'";

        var columns = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                columns.Add(reader.GetString(0));
        }

        Assert.DoesNotContain(columns, c => c.Contains("balance", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(columns, c => c == "actor_id"); // sanity: the table was actually inspected
    }
}
