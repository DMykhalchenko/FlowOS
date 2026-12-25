// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #8695 / INV-PAY-021 — ClearTerminalQueuedMonobankCallbackBodies erases the ciphertext of rows that went terminal
// BEFORE the aggregate learned to discard it in the transition. Every other test here migrates an empty database,
// where an UPDATE that touches nothing passes identically to one that works, so the rows are inserted at the schema
// of the previous migration and then migrated. The Pending row is the control: it must keep its body, because replay
// still needs it, and it is what shows the WHERE clause selects by status rather than clearing the whole table.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class QueuedCallbackBodyClearMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforeMigration = "20261021074027_AddOrderPayByUtc";
    private const string ClearMigration = "20261027215711_ClearTerminalQueuedMonobankCallbackBodies";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"queued_callback_clear_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Theory]
    [InlineData("Replayed")]
    [InlineData("Expired")]
    [InlineData("VerificationFailed")]
    public async Task ATerminalRowFromBeforeTheFix_LosesItsBodyAndSignature(string status)
    {
        var terminal = Guid.NewGuid();
        var pending = Guid.NewGuid();

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeMigration);

        await InsertAsync(terminal, status, "cipher-of-a-body-with-a-card-token", "signature-a");
        await InsertAsync(pending, "Pending", "cipher-still-needed-for-replay", "signature-b");

        Assert.Equal(("cipher-of-a-body-with-a-card-token", "signature-a"), await ReadAsync(terminal));

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(ClearMigration);

        Assert.Equal(("", ""), await ReadAsync(terminal));
        Assert.Equal(("cipher-still-needed-for-replay", "signature-b"), await ReadAsync(pending));
    }

    private async Task InsertAsync(Guid id, string status, string body, string signature)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO payments.queued_monobank_callbacks
                (id, tenant_id, monobank_invoice_id, payment_id, is_wallet_callback,
                 raw_body_ciphertext, x_sign_base64, received_at, status, resolved_at)
            VALUES
                (@id, @tenant, @invoice, @payment, true, @body, @signature, now(), @status,
                 CASE WHEN @status = 'Pending' THEN NULL ELSE now() END);
            """, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", Guid.NewGuid());
        command.Parameters.AddWithValue("invoice", $"inv-{id:N}");
        command.Parameters.AddWithValue("payment", Guid.NewGuid());
        command.Parameters.AddWithValue("body", body);
        command.Parameters.AddWithValue("signature", signature);
        command.Parameters.AddWithValue("status", status);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<(string Body, string Signature)> ReadAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT raw_body_ciphertext, x_sign_base64 FROM payments.queued_monobank_callbacks WHERE id = @id;", connection);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetString(0), reader.GetString(1));
    }
}
