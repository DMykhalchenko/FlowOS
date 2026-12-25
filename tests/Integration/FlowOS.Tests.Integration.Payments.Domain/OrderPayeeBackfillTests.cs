// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// DEC-094 rule 1 (#4544) — AddOrderPayee adds payee_kind/payee_id to payments.orders. Every other test
// in this project migrates an EMPTY database, where a backfill that writes nothing passes identically to
// one that writes correctly. This one runs the migration over orders that already exist.
//
// It matters because those rows are live debts. An order left unowned — which is what EF's generated
// NOT NULL defaults ("" and the empty Guid) would have produced — resolves to no provider connection at
// all, so every existing outstanding booking would refuse its checkout with
// `payment.provider_not_connected` on the next attempt, and nothing about the deploy would look wrong.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class OrderPayeeBackfillTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforePayeeMigration = "20260826231350_PaymentConnectionOwnerSubject";
    private const string PayeeMigration = "20260827050059_AddOrderPayee";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"order_payee_backfill_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ThePayeeMigration_OwesEveryPreExistingOrderToItsOwnStudio()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var orderA = Guid.NewGuid();
        var orderB = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforePayeeMigration);

        // Two tenants, because a backfill that wrote one constant — or read the wrong row's tenant —
        // would still leave no order without a payee.
        await ExecuteAsync($"""
            INSERT INTO payments.orders
                (id, tenant_id, client_id, amount_due_kopecks, description, created_at, subject_refs)
            VALUES
                ('{orderA}', '{tenantA}', '{Guid.NewGuid()}', 25000, 'Хатха-йога', '{now:O}', ARRAY['booking-a']),
                ('{orderB}', '{tenantB}', '{Guid.NewGuid()}', 40000, 'Абонемент', '{now:O}', ARRAY['membership-b']);
            """);

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(PayeeMigration);

        Assert.Equal((tenantA, "Studio"), await ReadPayeeAsync(orderA));
        Assert.Equal((tenantB, "Studio"), await ReadPayeeAsync(orderB));

        // Closed afterwards, not merely populated: a nullable payee would let a later insert reintroduce
        // an order the domain cannot route — the state Order.Create refuses at construction.
        Assert.False(await IsNullableAsync("payee_kind"));
        Assert.False(await IsNullableAsync("payee_id"));
    }

    // The Down path REFUSES rather than dropping columns that carry practitioner payees, because for a
    // Studio payee the value is recoverable from tenant_id and for a practitioner it is recorded nowhere
    // else. Asserted here rather than trusted from the SQL: a RAISE EXCEPTION inside a DO block is
    // exactly the kind of thing that reads correct and never fires.
    [Fact]
    public async Task Reverting_IsRefused_WhileAnOrderIsOwedToAPractitioner()
    {
        var tenant = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(PayeeMigration);

        await ExecuteAsync($"""
            INSERT INTO payments.orders
                (id, tenant_id, payee_kind, payee_id, client_id, amount_due_kopecks, description, created_at, subject_refs)
            VALUES
                ('{Guid.NewGuid()}', '{tenant}', 'Practitioner', '{Guid.NewGuid()}', '{Guid.NewGuid()}',
                 25000, 'Хатха-йога', '{now:O}', ARRAY['booking-c']);
            """);

        await using var context = new PaymentsDbContext(Options());
        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            context.GetService<IMigrator>().MigrateAsync(BeforePayeeMigration));

        Assert.Contains("practitioner-owned payees", refusal.MessageText);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<(Guid PayeeId, string PayeeKind)> ReadPayeeAsync(Guid orderId)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT payee_id, payee_kind FROM payments.orders WHERE id = @id;", connection);
        command.Parameters.AddWithValue("id", orderId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetGuid(0), reader.GetString(1));
    }

    private async Task<bool> IsNullableAsync(string column)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT is_nullable FROM information_schema.columns
            WHERE table_schema = 'payments' AND table_name = 'orders' AND column_name = @column;
            """, connection);
        command.Parameters.AddWithValue("column", column);
        return Assert.IsType<string>(await command.ExecuteScalarAsync()) == "YES";
    }
}
