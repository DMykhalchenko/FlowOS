// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// DEC-095/ADR-0019 (#4545) — PaymentConnectionOwnerSubject renames tenant_id to owner_id and adds
// owner_kind. Every other test in this project calls MigrateAsync on an EMPTY database, where there is
// nothing to backfill and nothing to lose — so the same migration passes all of them whether or not it
// preserves a single existing row. This one runs it over rows that already exist.
//
// The stakes are why it is worth its container: these rows hold live, encrypted merchant credentials
// whose plaintext exists nowhere else and which the studio cannot simply re-enter — they are issued by
// the provider. A drop-and-re-add instead of a rename would destroy them with no error anywhere.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PaymentConnectionOwnerBackfillTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforeOwnerMigration = "20260812210756_ClearPreScopeAttemptLapseMarkers";
    private const string OwnerMigration = "20260826231350_PaymentConnectionOwnerSubject";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_conn_backfill_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task TheOwnerMigration_GivesEveryPreExistingConnectionToItsOwnStudio_AndDoesNotTouchTheCredential()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var idA = Guid.NewGuid();
        var idB = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeOwnerMigration);

        // Two tenants, because a backfill that wrote one constant — or picked the wrong row's tenant —
        // would still satisfy "no row is left without an owner".
        await ExecuteAsync($"""
            INSERT INTO payments.payment_provider_connections
                (id, tenant_id, provider, status, credential_ciphertext, credential_version,
                 connected_by_user_id, connected_at, updated_at)
            VALUES
                ('{idA}', '{tenantA}', 0, 0, 'cipher-A', 1, '{Guid.NewGuid()}', '{now:O}', '{now:O}'),
                ('{idB}', '{tenantB}', 1, 0, 'cipher-B', 3, '{Guid.NewGuid()}', '{now:O}', '{now:O}');
            """);

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(OwnerMigration);

        Assert.Equal((tenantA, "Studio", "cipher-A"), await ReadAsync(idA));
        Assert.Equal((tenantB, "Studio", "cipher-B"), await ReadAsync(idB));

        // The column is closed afterwards, not merely populated: a nullable owner_kind would let a later
        // insert reintroduce a row the domain cannot parse.
        Assert.False(await IsNullableAsync("owner_kind"));
        Assert.False(await IsNullableAsync("owner_id"));

        // The rebuilt uniqueness constraint. It is created BY THE MIGRATION rather than declared on the
        // model (EF cannot index complex-property members), which makes it exactly the kind of constraint
        // that can quietly fail to exist — the model snapshot would never notice.
        Assert.True(await IndexExistsAsync("uq_payment_provider_connections_owner_provider"));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<(Guid OwnerId, string OwnerKind, string Credential)> ReadAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT owner_id, owner_kind, credential_ciphertext FROM payments.payment_provider_connections WHERE id = @id;", connection);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetGuid(0), reader.GetString(1), reader.GetString(2));
    }

    private async Task<bool> IsNullableAsync(string column)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT is_nullable FROM information_schema.columns
            WHERE table_schema = 'payments' AND table_name = 'payment_provider_connections'
              AND column_name = @column;
            """, connection);
        command.Parameters.AddWithValue("column", column);
        return Assert.IsType<string>(await command.ExecuteScalarAsync()) == "YES";
    }

    private async Task<bool> IndexExistsAsync(string indexName)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_indexes WHERE schemaname = 'payments' AND indexname = @name;", connection);
        command.Parameters.AddWithValue("name", indexName);
        return Convert.ToInt64(await command.ExecuteScalarAsync()) == 1;
    }
}
