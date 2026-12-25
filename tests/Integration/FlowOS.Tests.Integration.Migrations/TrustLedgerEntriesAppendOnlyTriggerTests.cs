// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using TrustLedgerAggregate = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustLedger;

namespace FlowOS.Tests.Integration.Migrations;

// DEC-054 (#1301, P0): the append-only guarantee (invariant 6) is enforced at the DB layer, not
// only by domain record-immutability and the append-only repository — a direct-SQL slip or a
// future buggy migration must not be able to mutate immutable trust history. This drives the
// trigger through raw SQL, not through the repository, because the repository/aggregate expose
// no update or delete path at all — the trigger is the defense against callers that bypass them.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class TrustLedgerEntriesAppendOnlyTriggerTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_trust_ledger_trigger_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PractitionerDbContext> Options() =>
        new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    private async Task<Guid> SeedOneEntryAsync()
    {
        await using var ctx = new PractitionerDbContext(Options());
        await ctx.Database.MigrateAsync();

        var actorId = new PlatformActorId(Guid.NewGuid());
        var counterparty = TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));
        var signaller = TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));

        var ledger = TrustLedgerAggregate.Open(actorId);
        ledger.AppendActEntry(
            TrustActType.KnowledgeStrengthened,
            new TrustDelta(1m),
            TrustMultiplier.Neutral(),
            signaller,
            [signaller, counterparty],
            new WeightConfigVersion("neutral-v1"));

        ctx.Add(ledger);
        await ctx.SaveChangesAsync();

        return ledger.Entries.Single().Id.Value;
    }

    [Fact]
    public async Task Delete_IsRejectedByTrigger()
    {
        var entryId = await SeedOneEntryAsync();

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM practitioner.trust_ledger_entries WHERE id = @id";
        cmd.Parameters.AddWithValue("id", entryId);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Contains("append-only", ex.MessageText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task NonSentinelUpdate_IsRejectedByTrigger()
    {
        var entryId = await SeedOneEntryAsync();

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE practitioner.trust_ledger_entries SET base_delta = 999 WHERE id = @id";
        cmd.Parameters.AddWithValue("id", entryId);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Contains("append-only", ex.MessageText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SentinelSwapUpdate_TouchingOnlySubjectRefs_Succeeds()
    {
        var entryId = await SeedOneEntryAsync();
        var sentinel = Guid.Empty;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using (var cmd = conn.CreateCommand())
        {
            // DEC-055 — the sole permitted UPDATE: swap subject_refs / signaller_subject_ref to the
            // erasure sentinel and touch nothing else.
            cmd.CommandText = """
                UPDATE practitioner.trust_ledger_entries
                SET signaller_subject_ref = @sentinel,
                    subject_refs = @sentinel::text || ',' || split_part(subject_refs, ',', 2)
                WHERE id = @id
                """;
            cmd.Parameters.AddWithValue("sentinel", sentinel);
            cmd.Parameters.AddWithValue("id", entryId);

            var affected = await cmd.ExecuteNonQueryAsync();
            Assert.Equal(1, affected);
        }

        await using var verify = conn.CreateCommand();
        verify.CommandText = "SELECT signaller_subject_ref FROM practitioner.trust_ledger_entries WHERE id = @id";
        verify.Parameters.AddWithValue("id", entryId);
        var reread = (Guid)(await verify.ExecuteScalarAsync())!;
        Assert.Equal(sentinel, reread);
    }

    [Fact]
    public async Task NormalAppend_InsertIsUnaffectedByTrigger()
    {
        // The trigger fires BEFORE UPDATE OR DELETE only; AppendActEntry's ordinary INSERT path
        // (the app runtime role's normal write) must remain unaffected (DEC-054 DoD).
        await using var ctx = new PractitionerDbContext(Options());
        await ctx.Database.MigrateAsync();

        var actorId = new PlatformActorId(Guid.NewGuid());
        var signaller = TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));
        var counterparty = TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));

        var ledger = TrustLedgerAggregate.Open(actorId);
        ledger.AppendActEntry(
            TrustActType.KnowledgeStrengthened,
            new TrustDelta(1m),
            TrustMultiplier.Neutral(),
            signaller,
            [signaller, counterparty],
            new WeightConfigVersion("neutral-v1"));

        ctx.Add(ledger);
        await ctx.SaveChangesAsync();

        await using var reload = new PractitionerDbContext(Options());
        var reloaded = await reload.TrustLedgers.FirstAsync(l => l.ActorId == actorId);
        Assert.Equal(1, reloaded.EntryCount);
    }
}
