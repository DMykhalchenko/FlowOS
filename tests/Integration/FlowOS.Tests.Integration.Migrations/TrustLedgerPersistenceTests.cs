using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class TrustLedgerPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_trust_persistence_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PractitionerDbContext> Options() =>
        new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    // DEC-029 A — an entry's opaque TrustSubjectRef subjects/signaller survive an EF round-trip
    // (value comparer + comma-joined opaque UUIDs), preserving order and equality after reload.
    [Fact]
    public async Task TrustLedgerEntry_RoundTripsOpaqueSubjects()
    {
        await using (var ctx = new PractitionerDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actor = PlatformActorId.New();
        var signaller = TrustSubjectRef.From(PlatformActorId.New());
        var other = TrustSubjectRef.From(PlatformActorId.New());

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var ledger = TrustLedger.Open(actor);
            ledger.AppendActEntry(
                TrustActType.SessionCompleted,
                new TrustDelta(1m),
                TrustMultiplier.Neutral(),
                signaller,
                [signaller, other],
                new WeightConfigVersion("neutral-v1"));

            ctx.TrustLedgers.Add(ledger);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var reloaded = await ctx.TrustLedgers
                .Include("_entries")
                .FirstAsync(l => l.ActorId == actor);

            var entry = Assert.Single(reloaded.Entries);
            Assert.Equal(signaller, entry.Signaller);
            Assert.True(entry.Subjects.SequenceEqual([signaller, other]));
            Assert.Equal(new WeightConfigVersion("neutral-v1"), entry.WeightVersion);
        }
    }
}
