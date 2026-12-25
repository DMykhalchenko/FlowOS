// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

// #12071 — the migration lifts an operator's dunning hold that outlived its case: any status but PastDue (2) loses it, a PastDue row keeps
// it. Only provable against rows that predate the migration — same shape as ConversionLeadEmailAnonymisedMigrationTests.
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class ClearDunningHoldOutsidePastDueMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Before = "20261202173056_ReplacePaidPeriodStartWithPendingExtensionPeriod";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_dunninghold_migration_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task AHoldLeftOnAnActiveOrCancelledRowIsLifted_APastDueRowKeepsIt()
    {
        var active = Guid.NewGuid();
        var cancelled = Guid.NewGuid();
        var pastDue = Guid.NewGuid();

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync(Before);

        await ExecuteAsync($"""
            INSERT INTO platform.subscriptions
                (id, subject_kind, subject_id, plan, status, period, started_at, dunning_attempt, cancel_requested,
                 grace_granted_in_case, suspended_by_operator, trial_extended, dunning_held_at)
            VALUES
                ('{active}', 0, '{Guid.NewGuid()}', 1, 1, 0, now(), 0, false, false, false, false, now()),
                ('{cancelled}', 0, '{Guid.NewGuid()}', 1, 4, 0, now(), 0, false, false, false, false, now()),
                ('{pastDue}', 0, '{Guid.NewGuid()}', 1, 2, 0, now(), 1, false, false, false, false, now());
            """);

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync();

        Assert.False(await IsHeldAsync(active));
        Assert.False(await IsHeldAsync(cancelled));
        Assert.True(await IsHeldAsync(pastDue));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<bool> IsHeldAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT dunning_held_at IS NOT NULL FROM platform.subscriptions WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        return (bool)(await command.ExecuteScalarAsync())!;
    }
}
