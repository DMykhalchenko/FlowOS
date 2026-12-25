// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

// #7588 (DEC-323) — a contact is kept only for an open lead. The migration that adds the steps also blanks the contact of
// a lead that was already closed (Dismissed was the only closed state before it). Only PROVEN against rows that predate
// the migration, which a test on an empty database cannot exercise — same shape as FeedbackAndConversionResolvedByMigrationTests.
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class ConversionLeadStepsMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Before = "20261026060652_ConversionRequestFromTheBoardForm";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_leadsteps_migration_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task ADismissedLeadLosesItsContact_AnOpenOneKeepsIt()
    {
        var dismissed = Guid.NewGuid();
        var answered = Guid.NewGuid();
        var unanswered = Guid.NewGuid();

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync(Before);

        await ExecuteAsync($"""
            INSERT INTO platform.conversion_leads
                (id, space_name, role, contact, city, submitted_at_utc, status)
            VALUES
                ('{dismissed}', 'Студія 1', 'Owner', '@closed_one', 'Київ', now(), 'Dismissed'),
                ('{answered}', 'Студія 2', 'Owner', '@in_work_one', 'Львів', now(), 'Answered'),
                ('{unanswered}', 'Студія 3', 'Teacher', '+380671234567', 'Одеса', now(), 'Unanswered');
            """);

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync();

        Assert.Null(await ReadContactAsync(dismissed));
        Assert.Equal("@in_work_one", await ReadContactAsync(answered));
        Assert.Equal("+380671234567", await ReadContactAsync(unanswered));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<string?> ReadContactAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT contact FROM platform.conversion_leads WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? null : (string)result;
    }
}
