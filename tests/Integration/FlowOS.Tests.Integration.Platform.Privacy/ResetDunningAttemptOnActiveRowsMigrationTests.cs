// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

// #12072 — the migration resets the failed attempts an Active row kept from an earlier case; a PastDue or Suspended row keeps its count.
// Only provable against rows that predate the migration — same shape as ConversionLeadEmailAnonymisedMigrationTests.
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class ResetDunningAttemptOnActiveRowsMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Before = "20261202173056_ReplacePaidPeriodStartWithPendingExtensionPeriod";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_dunningcount_migration_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task AnActiveRowsStaleCountIsReset_PastDueAndSuspendedRowsKeepTheirs()
    {
        var active = Guid.NewGuid();
        var pastDue = Guid.NewGuid();
        var suspended = Guid.NewGuid();

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync(Before);

        await ExecuteAsync($"""
            INSERT INTO platform.subscriptions
                (id, subject_kind, subject_id, plan, status, period, started_at, dunning_attempt, cancel_requested,
                 grace_granted_in_case, suspended_by_operator, trial_extended)
            VALUES
                ('{active}', 0, '{Guid.NewGuid()}', 1, 1, 0, now(), 3, false, false, false, false),
                ('{pastDue}', 0, '{Guid.NewGuid()}', 1, 2, 0, now(), 2, false, false, false, false),
                ('{suspended}', 0, '{Guid.NewGuid()}', 1, 3, 0, now(), 3, false, false, false, false);
            """);

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync();

        Assert.Equal(0, await CountAsync(active));
        Assert.Equal(2, await CountAsync(pastDue));
        Assert.Equal(3, await CountAsync(suspended));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<int> CountAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT dunning_attempt FROM platform.subscriptions WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        return (int)(await command.ExecuteScalarAsync())!;
    }
}
