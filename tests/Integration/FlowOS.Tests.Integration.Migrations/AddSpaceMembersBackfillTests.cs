// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// DEC-257 item 3 / #7435 — «existing Host accounts are mapped without losing access». The creator of a tenant is its owner: a tenant with exactly ONE Host has an
// unambiguous creator and gets an Owner row; a tenant with several gets none, and SpaceAuthority reads it as «every Host owns». A fresh database has nothing to map, so
// the users are inserted at the schema BEFORE the migration and then migrated.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class AddSpaceMembersBackfillTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string PreviousMigration = "20261113182620_AddTenantDefaultMinBookings";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_space_members_backfill_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ASpaceWithOneHost_GetsThatHostAsItsOwner_AndASpaceWithSeveralGetsNone()
    {
        var single = TenantId.New();
        var shared = TenantId.New();
        Guid onlyHost;
        Guid teacherOfSingle;

        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var host = await AddUserAsync(ctx, single, "+380671130001", FlowOSRoles.Host);
            var teacher = await AddUserAsync(ctx, single, "+380671130002", FlowOSRoles.Teacher);
            await AddUserAsync(ctx, shared, "+380671130003", FlowOSRoles.Host);
            await AddUserAsync(ctx, shared, "+380671130004", FlowOSRoles.Host);
            onlyHost = host;
            teacherOfSingle = teacher;
        }

        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using var read = new PlatformDbContext(Options());
        var owners = await read.SpaceMembers.AsNoTracking().ToListAsync();

        var owner = Assert.Single(owners);
        Assert.Equal(single, owner.TenantId);
        Assert.Equal(onlyHost, owner.ActorId.Value);
        Assert.DoesNotContain(owners, m => m.ActorId.Value == teacherOfSingle);
        Assert.DoesNotContain(owners, m => m.TenantId == shared);
    }

    private static async Task<Guid> AddUserAsync(PlatformDbContext ctx, TenantId tenant, string phone, string roleName)
    {
        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create(phone), tenant, $"{Guid.NewGuid():N}@example.com");
        user.NormalizedUserName = user.UserName!.ToUpperInvariant();
        user.NormalizedEmail = user.Email!.ToUpperInvariant();
        await InsertAtTheHistoricalSchemaAsync(ctx, user);

        var role = await ctx.Roles.SingleOrDefaultAsync(r => r.Name == roleName);
        if (role is null)
        {
            role = new FlowOSRole(roleName) { NormalizedName = roleName.ToUpperInvariant() };
            ctx.Roles.Add(role);
            await ctx.SaveChangesAsync();
        }

        ctx.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        await ctx.SaveChangesAsync();
        return user.Id;
    }

    // This test seeds users while the database is at an OLD migration, so the current model's insert names columns that do not exist yet
    // (the next column added to AspNetUsers broke it, #7556). The row is written with the columns the database has, taken from the model.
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
