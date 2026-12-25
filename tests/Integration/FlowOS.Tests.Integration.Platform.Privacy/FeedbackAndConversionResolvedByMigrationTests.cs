// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

// #6022 — resolved_by on both feedback_submissions and conversion_leads moves from free text (the
// signed-in operator's Identity.Name, a raw phone number for a phone-keyed account, DEC-116 (ruling 3 is DEC-117's)) to a
// PlatformActorId. Free text cannot be recovered into an actor id, so the migration blanks anything that
// is not already a well-formed UUID string before converting the column — plausible on inspection, but
// only PROVEN against rows that predate the migration, which every other test in this project (an empty
// database) cannot exercise. Same shape as OperatorAuditMigrationTests/PaymentConnectionOwnerBackfillTests
// in this project: seed pre-migration rows, run IMigrator in two steps, assert the outcome.
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class FeedbackAndConversionResolvedByMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Before = "20260921223446_AddSubjectHiding";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_resolvedby_migration_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task FeedbackSubmissions_LegacyFreeTextResolvedBy_IsBlanked_AWellFormedUuid_Survives()
    {
        var blankedByPhone = Guid.NewGuid();
        var blankedByEmail = Guid.NewGuid();
        var survivor = Guid.NewGuid();
        var alreadyNull = Guid.NewGuid();
        var survivorActorId = Guid.NewGuid();

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync(Before);

        await ExecuteAsync($"""
            INSERT INTO platform.feedback_submissions
                (id, message, submitted_at_utc, status, resolved_by)
            VALUES
                ('{blankedByPhone}', 'msg', now(), 'Resolved', '+380501234567'),
                ('{blankedByEmail}', 'msg', now(), 'Resolved', 'operator@example.test'),
                ('{survivor}', 'msg', now(), 'Resolved', '{survivorActorId}'),
                ('{alreadyNull}', 'msg', now(), 'New', NULL);
            """);

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync();

        Assert.Null(await ReadResolvedByAsync("feedback_submissions", blankedByPhone));
        Assert.Null(await ReadResolvedByAsync("feedback_submissions", blankedByEmail));
        Assert.Equal(survivorActorId, await ReadResolvedByAsync("feedback_submissions", survivor));
        Assert.Null(await ReadResolvedByAsync("feedback_submissions", alreadyNull));

        Assert.Equal("uuid", await ReadColumnTypeAsync("feedback_submissions", "resolved_by"));
    }

    [Fact]
    public async Task ConversionLeads_LegacyFreeTextResolvedBy_IsBlanked_AWellFormedUuid_Survives()
    {
        var blankedByPhone = Guid.NewGuid();
        var survivor = Guid.NewGuid();
        var survivorActorId = Guid.NewGuid();

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync(Before);

        await ExecuteAsync($"""
            INSERT INTO platform.conversion_leads
                (id, name, email, city, submitted_at_utc, status, resolved_by)
            VALUES
                ('{blankedByPhone}', 'Lead', 'lead1@example.test', 'Kyiv', now(), 'Answered', '+380501234567'),
                ('{survivor}', 'Lead', 'lead2@example.test', 'Lviv', now(), 'Answered', '{survivorActorId}');
            """);

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync();

        Assert.Null(await ReadResolvedByAsync("conversion_leads", blankedByPhone));
        Assert.Equal(survivorActorId, await ReadResolvedByAsync("conversion_leads", survivor));

        Assert.Equal("uuid", await ReadColumnTypeAsync("conversion_leads", "resolved_by"));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<Guid?> ReadResolvedByAsync(string table, Guid id)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"SELECT resolved_by FROM platform.{table} WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? null : (Guid)result;
    }

    private async Task<string> ReadColumnTypeAsync(string table, string column)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT data_type FROM information_schema.columns "
            + "WHERE table_schema = 'platform' AND table_name = @table AND column_name = @column",
            connection);
        command.Parameters.AddWithValue("table", table);
        command.Parameters.AddWithValue("column", column);
        return (string)(await command.ExecuteScalarAsync())!;
    }
}
