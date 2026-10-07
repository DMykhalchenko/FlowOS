// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #6978 / DEC-163 slice 5b — AddRecurringScheduleOnlineFormat makes recurring_schedules.hall_id nullable and
// adds format + meeting_link. Asserted against ROWS THAT ALREADY EXIST (a fresh database has nothing to
// backfill, so a smoke test passes either way) and through the REAL handlers and repositories, because the
// aggregate refusing a bad shape proves nothing about the CHECK constraints under a hand-written UPDATE.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class RecurringScheduleOnlineFormatPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string BeforeMigration = "20261006144247_AddScheduleSlotOnlineFormat";
    private const string Room = "https://zoom.us/j/123456789?room=main";

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"flowos_recurring_online_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<SchedulingDbContext> Options() =>
        new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_connectionString).Options;

    private sealed class ProStudio : IProEntitlementQuery
    {
        public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    [Fact]
    public async Task TheMigration_LeavesAnExistingTemplateInPersonWithItsHallAndNoLink()
    {
        var tenant = Guid.NewGuid();
        var hall = Guid.NewGuid();
        var series = Guid.NewGuid();

        await using (var ctx = new SchedulingDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeMigration);

        await ExecuteAsync($"""
            INSERT INTO scheduling.recurring_schedules
                (id, tenant_id, title, discipline, capacity, hall_id, day_of_week, start_time, duration, owner_kind, owner_id)
            VALUES
                ('{series}', '{tenant}', 'Monday Yoga', 'Hatha', 10, '{hall}', 1,
                 interval '9 hours', interval '1 hour', 'Studio', '{tenant}');
            """);

        await using (var ctx = new SchedulingDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var row = await ReadAsync(series);
        Assert.Equal("InPerson", row.Format);
        Assert.Null(row.MeetingLink);
        Assert.Equal(hall, row.HallId);
    }

    [Fact]
    public async Task OnlineTemplate_RoundTripsThroughTheRealHandlers_AndMintsOnlineOccurrencesWithNoHall()
    {
        await using (var ctx = new SchedulingDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        Guid scheduleId;
        await using (var ctx = new SchedulingDbContext(Options()))
        {
            var create = new CreateRecurringScheduleHandler(
                new RecurringScheduleRepository(ctx), new HallRepository(ctx), new ProStudio());
            scheduleId = (await create.HandleAsync(
                new CreateRecurringScheduleCommand(tenant, "Yoga online", "Hatha", 12, null, DayOfWeek.Monday,
                    TimeSpan.FromHours(9), TimeSpan.FromHours(1), HallId: null, ClassFormat.Online, Room),
                CancellationToken.None)).ScheduleId;
        }

        var row = await ReadAsync(scheduleId);
        Assert.Equal("Online", row.Format);
        Assert.Equal(Room, row.MeetingLink);
        Assert.Null(row.HallId);

        var from = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await using (var ctx = new SchedulingDbContext(Options()))
        {
            var materialise = new MaterialiseRecurringSlotsHandler(
                new RecurringScheduleRepository(ctx), new ScheduleSlotRepository(ctx), new ProStudio());
            var result = await materialise.HandleAsync(
                new MaterialiseRecurringSlotsCommand(tenant, new RecurringScheduleId(scheduleId), from, from.AddDays(28), "Europe/Kyiv"),
                CancellationToken.None);
            Assert.Equal(4, result.SlotCount);
        }

        Assert.Equal(4, await CountAsync(
            $"SELECT count(*) FROM scheduling.schedule_slots WHERE recurrence_group_id = '{scheduleId}' " +
            $"AND format = 'Online' AND meeting_link = '{Room}' AND hall_id IS NULL AND event_type = 'Series';"));
    }

    [Theory]
    [InlineData("'Online'", "NULL", "NULL", "ck_recurring_schedules_online_link")]
    [InlineData("'Online'", "'https://zoom.us/j/1'", "'" + "11111111-1111-1111-1111-111111111111" + "'", "ck_recurring_schedules_online_hall")]
    [InlineData("'InPerson'", "'https://zoom.us/j/1'", "'" + "11111111-1111-1111-1111-111111111111" + "'", "ck_recurring_schedules_online_link")]
    [InlineData("'InPerson'", "NULL", "NULL", "ck_recurring_schedules_online_hall")]
    public async Task ADatabaseUpdateCannotProduceAnImpossibleTemplate(string format, string link, string hall, string constraint)
    {
        await using (var ctx = new SchedulingDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = Guid.NewGuid();
        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync($"""
            INSERT INTO scheduling.recurring_schedules
                (id, tenant_id, title, discipline, capacity, hall_id, day_of_week, start_time, duration, owner_kind, owner_id, format, meeting_link)
            VALUES
                ('{Guid.NewGuid()}', '{tenant}', 'Bad', 'Hatha', 10, {hall}, 1,
                 interval '9 hours', interval '1 hour', 'Studio', '{tenant}', {format}, {link});
            """));

        Assert.Equal(constraint, ex.ConstraintName);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<long> CountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<(string Format, string? MeetingLink, Guid? HallId)> ReadAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT format, meeting_link, hall_id FROM scheduling.recurring_schedules WHERE id = @id;", connection);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetGuid(2));
    }
}
