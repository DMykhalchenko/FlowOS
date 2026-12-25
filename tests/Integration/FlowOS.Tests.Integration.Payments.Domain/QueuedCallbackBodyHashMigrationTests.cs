// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #10905 (audit B1) / INV-PAY-021 — the queue used to hold ONE row per (tenant, invoice, kind), so the first delivery shut out every later one. The key now
// carries the hash of the body: a row queued before the migration keeps working under the empty hash, a distinct body for the same invoice can sit beside it,
// and an identical body still collides. Rows are inserted at the schema BEFORE the migration and then migrated, because a test on an empty database
// would pass identically for an index that did nothing.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class QueuedCallbackBodyHashMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforeMigration = "20261116082246_AddTenantPaymentSettings";
    private const string BodyHashMigration = "20261119124609_QueuedMonobankCallbackBodyHash";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"queued_callback_hash_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ARowQueuedBeforeTheMigration_KeepsWorking_AndADistinctBodyCanSitBesideIt()
    {
        var tenant = Guid.NewGuid();
        var invoice = $"inv-{Guid.NewGuid():N}";

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeMigration);

        await InsertAsync(tenant, invoice, bodyHash: null);

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BodyHashMigration);

        Assert.Equal([""], await HashesAsync(tenant, invoice));

        await InsertAsync(tenant, invoice, bodyHash: "hash-of-the-success");
        Assert.Equal(["", "hash-of-the-success"], await HashesAsync(tenant, invoice));

        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(tenant, invoice, bodyHash: "hash-of-the-success"));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
    }

    private async Task InsertAsync(Guid tenant, string invoice, string? bodyHash)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        var columns = bodyHash is null ? "" : ", body_hash";
        var values = bodyHash is null ? "" : ", @hash";
        await using var command = new NpgsqlCommand($"""
            INSERT INTO payments.queued_monobank_callbacks
                (id, tenant_id, monobank_invoice_id, payment_id, is_wallet_callback,
                 raw_body_ciphertext, x_sign_base64, received_at, status{columns})
            VALUES
                (@id, @tenant, @invoice, @payment, false, 'cipher', 'sig', now(), 'Pending'{values});
            """, connection);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("invoice", invoice);
        command.Parameters.AddWithValue("payment", Guid.NewGuid());
        if (bodyHash is not null)
            command.Parameters.AddWithValue("hash", bodyHash);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<string>> HashesAsync(Guid tenant, string invoice)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT body_hash FROM payments.queued_monobank_callbacks WHERE tenant_id = @tenant AND monobank_invoice_id = @invoice ORDER BY body_hash;",
            connection);
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("invoice", invoice);
        var hashes = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            hashes.Add(reader.GetString(0));
        return hashes;
    }
}
