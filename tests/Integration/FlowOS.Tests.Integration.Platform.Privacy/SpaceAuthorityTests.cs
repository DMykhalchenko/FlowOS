// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>D24-Q21 — the people of a space: today, the accounts holding Host whose home tenant is the space.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class SpaceAuthorityTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"space_authority_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PlatformDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options;

    private PlatformDbContext Db() => new(Options());

    private async Task<PlatformActorId> SeedAsync(TenantId studio, string phone, params string[] roles)
    {
        await using var db = Db();
        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create(phone), studio, $"{Guid.NewGuid():N}@example.com");
        user.NormalizedUserName = user.UserName!.ToUpperInvariant();
        user.NormalizedEmail = user.Email!.ToUpperInvariant();
        db.Users.Add(user);
        foreach (var name in roles)
        {
            var role = await db.Roles.SingleOrDefaultAsync(r => r.Name == name);
            if (role is null)
            {
                role = new FlowOSRole(name) { NormalizedName = name.ToUpperInvariant() };
                db.Roles.Add(role);
                await db.SaveChangesAsync();
            }

            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        }

        await db.SaveChangesAsync();
        return new PlatformActorId(user.Id);
    }

    [Fact]
    public async Task TheHostsOfTheSpace_AreItsPeople_AndOnlyThey()
    {
        var space = TenantId.New();
        var first = await SeedAsync(space, "+380671120001", FlowOSRoles.Host);
        var second = await SeedAsync(space, "+380671120002", FlowOSRoles.Host);
        await SeedAsync(space, "+380671120003", FlowOSRoles.Teacher);
        await SeedAsync(space, "+380671120004");
        await SeedAsync(TenantId.New(), "+380671120005", FlowOSRoles.Host);

        await using var db = Db();
        var people = await new SpaceAuthority(db).GetOwnersAndAdminsAsync(space, default);

        Assert.Equal(new[] { first.Value, second.Value }.Order(), people.Select(p => p.Value).Order());
    }

    [Fact]
    public async Task ASpaceWithNoHost_HasNoPeople()
    {
        await using var db = Db();

        Assert.Empty(await new SpaceAuthority(db).GetOwnersAndAdminsAsync(TenantId.New(), default));
    }

    [Fact]
    public async Task AHost_IsInTheirOwnSpace_AndNotInAnother()
    {
        var space = TenantId.New();
        var host = await SeedAsync(space, "+380671120006", FlowOSRoles.Host);

        await using var db = Db();
        var authority = new SpaceAuthority(db);
        Assert.True(await authority.IsOwnerOrAdminAsync(host, space, default));
        Assert.False(await authority.IsOwnerOrAdminAsync(host, TenantId.New(), default));
    }

    [Fact]
    public async Task ANonHostOfTheSpace_IsNotInIt()
    {
        var space = TenantId.New();
        var teacher = await SeedAsync(space, "+380671120007", FlowOSRoles.Teacher);

        await using var db = Db();
        Assert.False(await new SpaceAuthority(db).IsOwnerOrAdminAsync(teacher, space, default));
    }

    [Fact]
    public async Task TheListAndTheQuestion_AgreeForEveryone()
    {
        var space = TenantId.New();
        var host = await SeedAsync(space, "+380671120008", FlowOSRoles.Host);
        var other = await SeedAsync(space, "+380671120009", FlowOSRoles.Teacher);

        await using var db = Db();
        var authority = new SpaceAuthority(db);
        var people = (await authority.GetOwnersAndAdminsAsync(space, default)).Select(p => p.Value).ToHashSet();

        foreach (var actor in new[] { host, other })
            Assert.Equal(people.Contains(actor.Value), await authority.IsOwnerOrAdminAsync(actor, space, default));
    }
}
