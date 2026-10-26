// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

// #7588 3/3 (DEC-323) — the address of a lead from the earlier form goes when the lead closes. The migration blanks it for a
// lead that was already closed. Only PROVEN against rows that predate the migration, which a test on an empty database
// cannot exercise — same shape as ConversionLeadStepsMigrationTests.
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class ConversionLeadEmailAnonymisedMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Before = "20261026073238_ConversionLeadSteps";

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"platform_leademail_migration_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task AClosedEarlierFormLeadLosesItsEmail_AnOpenOneKeepsIt()
    {
        var dismissed = Guid.NewGuid();
        var spaceCreated = Guid.NewGuid();
        var answered = Guid.NewGuid();
        var unanswered = Guid.NewGuid();

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync(Before);

        await ExecuteAsync($"""
            INSERT INTO platform.conversion_leads
                (id, space_name, email, city, submitted_at_utc, status)
            VALUES
                ('{dismissed}', 'Оксана', 'closed1@example.com', 'Київ', now(), 'Dismissed'),
                ('{spaceCreated}', 'Марія', 'closed2@example.com', 'Львів', now(), 'SpaceCreated'),
                ('{answered}', 'Ірина', 'working@example.com', 'Одеса', now(), 'Answered'),
                ('{unanswered}', 'Олена', 'new@example.com', 'Харків', now(), 'Unanswered');
            """);

        await using (var ctx = Db())
            await ctx.GetService<IMigrator>().MigrateAsync();

        Assert.Null(await ReadEmailAsync(dismissed));
        Assert.Null(await ReadEmailAsync(spaceCreated));
        Assert.Equal("working@example.com", await ReadEmailAsync(answered));
        Assert.Equal("new@example.com", await ReadEmailAsync(unanswered));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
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
