// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// DEC-094 rule 1 (#4543) — AddScheduleSlotOwner gives ScheduleSlot and RecurringSchedule an owner
// distinct from their tenant. Every row that existed before hoteling is owned by the studio it belongs
// to, and that value is WRITTEN by the migration rather than defaulted: EF's generated version would
// have added both columns NOT NULL with Guid.Empty and "", leaving every pre-existing class owned by
// nobody — a state the aggregate refuses at construction but the database would have contained.
//
// This asserts the migration against ROWS THAT ALREADY EXIST, which is the only way to see the defect:
// a fresh database has nothing to backfill, so the same migration passes a smoke test either way.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class ScheduleSlotOwnerBackfillTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    // The migration immediately preceding the owner columns — the schema as it stood when every slot
    // was implicitly the venue's.
    private const string BeforeOwnerMigration = "20260826092809_AddPractitionerAvailability";
    private const string OwnerMigration = "20260826221421_AddScheduleSlotOwner";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_slot_owner_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<SchedulingDbContext> Options() =>
        new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task TheOwnerMigration_GivesEveryPreExistingSlotAndSeriesToItsOwnStudio_AndLeavesNoneUnowned()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var slotA = Guid.NewGuid();
        var slotB = Guid.NewGuid();
        var seriesA = Guid.NewGuid();

        await using (var ctx = new SchedulingDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeOwnerMigration);

        // Two tenants on purpose: a backfill that wrote one constant, or that picked the wrong row's
        // tenant, would still satisfy "nothing is unowned".
        await ExecuteAsync($"""
            INSERT INTO scheduling.halls (id, tenant_id, name, capacity)
            VALUES ('{Guid.NewGuid()}', '{tenantA}', 'Hall A', 20);
            """);

        await ExecuteAsync($"""
            INSERT INTO scheduling.schedule_slots
                (id, tenant_id, title, status, capacity, hall_id, discipline, event_type,
                 include_in_public_feed, updated_at, sequence, start_utc, end_utc)
            VALUES
                ('{slotA}', '{tenantA}', 'Morning Yoga', 0, 10, '{Guid.NewGuid()}', 'Hatha', 'Class',
                 true, now(), 0, now() + interval '1 day', now() + interval '1 day 1 hour'),
                ('{slotB}', '{tenantB}', 'Evening Yoga', 0, 10, '{Guid.NewGuid()}', 'Hatha', 'Class',
                 true, now(), 0, now() + interval '2 day', now() + interval '2 day 1 hour');

            INSERT INTO scheduling.recurring_schedules
                (id, tenant_id, title, discipline, capacity, hall_id, day_of_week, start_time, duration)
            VALUES
                ('{seriesA}', '{tenantA}', 'Monday Yoga', 'Hatha', 10, '{Guid.NewGuid()}', 1,
                 interval '9 hours', interval '1 hour');
            """);

        await using (var ctx = new SchedulingDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(OwnerMigration);

        Assert.Equal((tenantA, "Studio"), await ReadOwnerAsync("schedule_slots", slotA));
        Assert.Equal((tenantB, "Studio"), await ReadOwnerAsync("schedule_slots", slotB));
        Assert.Equal((tenantA, "Studio"), await ReadOwnerAsync("recurring_schedules", seriesA));

        // The column is closed afterwards, not merely populated: a nullable owner would let a later
        // insert reintroduce exactly the unowned row this migration exists to eliminate.
        Assert.False(await IsNullableAsync("schedule_slots", "owner_id"));
        Assert.False(await IsNullableAsync("schedule_slots", "owner_kind"));
        Assert.False(await IsNullableAsync("recurring_schedules", "owner_id"));
        Assert.False(await IsNullableAsync("recurring_schedules", "owner_kind"));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<(Guid OwnerId, string OwnerKind)> ReadOwnerAsync(string table, Guid id)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            $"SELECT owner_id, owner_kind FROM scheduling.{table} WHERE id = @id;", connection);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetGuid(0), reader.GetString(1));
    }

    private async Task<bool> IsNullableAsync(string table, string column)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT is_nullable FROM information_schema.columns
            WHERE table_schema = 'scheduling' AND table_name = @table AND column_name = @column;
            """, connection);
        command.Parameters.AddWithValue("table", table);
        command.Parameters.AddWithValue("column", column);
        var result = await command.ExecuteScalarAsync();
        return Assert.IsType<string>(result) == "YES";
    }
}
