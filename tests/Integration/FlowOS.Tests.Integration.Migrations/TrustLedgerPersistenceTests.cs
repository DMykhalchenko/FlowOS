using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

[Trait("Category", "RequiresContainer")]
public sealed class TrustLedgerPersistenceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_trust_persistence_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private DbContextOptions<PractitionerDbContext> Options() =>
        new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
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
