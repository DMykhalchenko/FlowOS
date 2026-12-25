// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #7553 / D34-O2 — «new accounts» are counted from the time the database stamps on insert. Two things must hold on a real PostgreSQL and
// nothing else pins them: an account saved AFTER the migration carries a time (the column default fires, no factory sets it), and an
// account that existed BEFORE it carries none — a registration time invented for it would be counted into a week it never joined.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class AddUserCreatedAtTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string PreviousMigration = "20261124222457_AddTenantCoverFocus";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_user_created_at_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task AnAccountSavedAfterTheMigration_IsStampedByTheDatabase()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        Guid id;
        await using (var ctx = new PlatformDbContext(Options()))
        {
            var user = NewUser("+380671220001");
            id = user.Id;
            ctx.Users.Add(user);
            await ctx.SaveChangesAsync();
        }

        await using var read = new PlatformDbContext(Options());
        var stamped = await read.Users.AsNoTracking().SingleAsync(u => u.Id == id);

        Assert.NotNull(stamped.CreatedAtUtc);
        Assert.True(stamped.CreatedAtUtc > new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task AnAccountThatExistedBeforeTheMigration_StaysWithoutATime()
    {
        Guid existing;
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var user = NewUser("+380671220002");
            existing = user.Id;
            await InsertAtTheHistoricalSchemaAsync(ctx, user);
        }

        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using var read = new PlatformDbContext(Options());
        var before = await read.Users.AsNoTracking().SingleAsync(u => u.Id == existing);

        Assert.Null(before.CreatedAtUtc);
    }

    private static FlowOSUser NewUser(string phone)
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(phone), $"{Guid.NewGuid():N}@example.com");
        user.NormalizedUserName = user.UserName!.ToUpperInvariant();
        user.NormalizedEmail = user.Email!.ToUpperInvariant();
        return user;
    }

    // The database is at the OLD migration, so the current model's insert would name a column that does not exist yet: the row is written
    // with the columns the database has (same helper as AddSpaceMembersBackfillTests, #7556).
    private static async Task InsertAtTheHistoricalSchemaAsync(PlatformDbContext ctx, FlowOSUser user)
    {
        var entityType = ctx.Model.FindEntityType(typeof(FlowOSUser))!;
        var connection = (Npgsql.NpgsqlConnection)ctx.Database.GetDbConnection();
        await ctx.Database.OpenConnectionAsync();

        var existing = new HashSet<string>(StringComparer.Ordinal);
        await using (var columns = new Npgsql.NpgsqlCommand(
            "SELECT column_name FROM information_schema.columns WHERE table_name = 'AspNetUsers'", connection))
        await using (var reader = await columns.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                existing.Add(reader.GetString(0));
        }

        var entry = ctx.Entry(user);
        var values = entityType.GetProperties()
            .Where(p => p.GetColumnName() is { } column && existing.Contains(column))
            .Select(p => (Column: p.GetColumnName()!, Value: p.GetValueConverter() is { } converter
                ? converter.ConvertToProvider(entry.Property(p.Name).CurrentValue)
                : entry.Property(p.Name).CurrentValue))
            .ToList();

        var sql = $"INSERT INTO \"AspNetUsers\" ({string.Join(", ", values.Select(v => $"\"{v.Column}\""))}) VALUES ({string.Join(", ", values.Select((_, i) => $"@p{i}"))})";
        await using var insert = new Npgsql.NpgsqlCommand(sql, connection);
        for (var i = 0; i < values.Count; i++)
            insert.Parameters.AddWithValue($"p{i}", values[i].Value ?? DBNull.Value);
        await insert.ExecuteNonQueryAsync();
    }
}
