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

    public async Task InitializeAsync()
    {
        var databaseName = $"flowos_space_members_backfill_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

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
        ctx.Users.Add(user);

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
}
