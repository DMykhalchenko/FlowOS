// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

// #7588 3/3 (DEC-323) — the address and the person's name of a lead from the earlier form go when the lead closes. The migration blanks it for a
// lead that was already closed. Only PROVEN against rows that predate the migration, which a test on an empty database
// cannot exercise — same shape as ConversionLeadStepsMigrationTests.
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class ConversionLeadEmailAnonymisedMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Before = "20261026073238_ConversionLeadSteps";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_leademail_migration_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task AClosedEarlierFormLeadLosesItsEmail_AnOpenOneKeepsIt()
    {
        var dismissed = Guid.NewGuid();
        var spaceCreated = Guid.NewGuid();
        var answered = Guid.NewGuid();
        var unanswered = Guid.NewGuid();
        var boardForm = Guid.NewGuid();

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync(Before);

        await ExecuteAsync($"""
            INSERT INTO platform.conversion_leads
                (id, space_name, email, role, city, submitted_at_utc, status)
            VALUES
                ('{dismissed}', 'Оксана', 'closed1@example.com', NULL, 'Київ', now(), 'Dismissed'),
                ('{spaceCreated}', 'Марія', 'closed2@example.com', NULL, 'Львів', now(), 'SpaceCreated'),
                ('{answered}', 'Ірина', 'working@example.com', NULL, 'Одеса', now(), 'Answered'),
                ('{unanswered}', 'Олена', 'new@example.com', NULL, 'Харків', now(), 'Unanswered'),
                ('{boardForm}', 'Студія «Кора»', NULL, 'Owner', 'Ужгород', now(), 'Dismissed');
            """);

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync();

        Assert.Null(await ReadEmailAsync(dismissed));
        Assert.Null(await ReadEmailAsync(spaceCreated));
        Assert.Equal("working@example.com", await ReadEmailAsync(answered));
        Assert.Equal("new@example.com", await ReadEmailAsync(unanswered));

        Assert.Equal("", await ReadNameAsync(dismissed));
        Assert.Equal("", await ReadNameAsync(spaceCreated));
        Assert.Equal("Ірина", await ReadNameAsync(answered));
        Assert.Equal("Студія «Кора»", await ReadNameAsync(boardForm));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<string?> ReadNameAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT space_name FROM platform.conversion_leads WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        return (string?)await command.ExecuteScalarAsync();
    }

    private async Task<string?> ReadEmailAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT email FROM platform.conversion_leads WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? null : (string)result;
    }
}
