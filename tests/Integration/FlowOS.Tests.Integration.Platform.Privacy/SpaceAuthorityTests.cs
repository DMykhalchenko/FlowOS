// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Access;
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

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"space_authority_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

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

    private async Task AddMemberAsync(SpaceMember member)
    {
        await using var db = Db();
        db.SpaceMembers.Add(member);
        await db.SaveChangesAsync();
    }

    private static readonly DateTimeOffset Now = new(2026, 11, 13, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AnActiveAdministrator_IsInTheSpace_AnInvitedOneIsNot()
    {
        var space = TenantId.New();
        var owner = await SeedAsync(space, "+380671120010", FlowOSRoles.Host);
        var accepted = await SeedAsync(TenantId.New(), "+380671120011", FlowOSRoles.Teacher);
        var pending = await SeedAsync(TenantId.New(), "+380671120012", FlowOSRoles.Teacher);
        var acceptedRow = SpaceMember.InviteAdministrator(space, accepted, owner, Now);
        acceptedRow.Accept(Now);
        await AddMemberAsync(acceptedRow);
        await AddMemberAsync(SpaceMember.InviteAdministrator(space, pending, owner, Now));

        await using var db = Db();
        var authority = new SpaceAuthority(db);

        Assert.True(await authority.IsOwnerOrAdminAsync(accepted, space, default));
        Assert.False(await authority.IsOwnerOrAdminAsync(pending, space, default));
        Assert.Contains(accepted.Value, (await authority.GetOwnersAndAdminsAsync(space, default)).Select(p => p.Value));
        Assert.DoesNotContain(pending.Value, (await authority.GetOwnersAndAdminsAsync(space, default)).Select(p => p.Value));
        Assert.Contains(space, await authority.GetSpacesOfAsync(accepted, default));
        Assert.DoesNotContain(space, await authority.GetSpacesOfAsync(pending, default));
    }

    [Fact]
    public async Task OnlyTheOwnerRow_OwnsASpaceThatHasOne()
    {
        var space = TenantId.New();
        var owner = await SeedAsync(space, "+380671120013", FlowOSRoles.Host);
        var otherHost = await SeedAsync(space, "+380671120014", FlowOSRoles.Host);
        await AddMemberAsync(SpaceMember.CreateOwner(space, owner, Now));

        await using var db = Db();
        var authority = new SpaceAuthority(db);

        Assert.True(await authority.IsOwnerAsync(owner, space, default));
        Assert.False(await authority.IsOwnerAsync(otherHost, space, default));
        Assert.True(await authority.IsOwnerOrAdminAsync(otherHost, space, default));
    }

    [Fact]
    public async Task ASpaceWithNoOwnerRow_IsOwnedByEveryHostOfIt_SoNobodyLosesAnArea()
    {
        var space = TenantId.New();
        var first = await SeedAsync(space, "+380671120015", FlowOSRoles.Host);
        var second = await SeedAsync(space, "+380671120016", FlowOSRoles.Host);
        var teacher = await SeedAsync(space, "+380671120017", FlowOSRoles.Teacher);

        await using var db = Db();
        var authority = new SpaceAuthority(db);

        Assert.True(await authority.IsOwnerAsync(first, space, default));
        Assert.True(await authority.IsOwnerAsync(second, space, default));
        Assert.False(await authority.IsOwnerAsync(teacher, space, default));
    }

    [Fact]
    public async Task AnAdministratorOfASpaceWithNoOwnerRow_IsNotItsOwner()
    {
        var space = TenantId.New();
        var host = await SeedAsync(space, "+380671120018", FlowOSRoles.Host);
        var admin = await SeedAsync(space, "+380671120019", FlowOSRoles.Host);
        await AddMemberAsync(SpaceMember.InviteAdministrator(space, admin, host, Now));

        await using var db = Db();
        var authority = new SpaceAuthority(db);

        Assert.True(await authority.IsOwnerAsync(host, space, default));
        Assert.False(await authority.IsOwnerAsync(admin, space, default));
    }
}
