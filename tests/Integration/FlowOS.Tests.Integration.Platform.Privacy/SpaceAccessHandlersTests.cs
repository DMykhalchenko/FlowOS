// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Platform.Domain.Access;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>DEC-257 / #7435 — the owner invites an administrator, who holds nothing until they accept; removal takes everything back.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class SpaceAccessHandlersTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"space_access_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // The interceptor is what writes an aggregate's events to the outbox (ADR-0015); a bare context would drop them, so the context of every test here carries it.
    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .AddInterceptors(new DomainEventOutboxInterceptor(TimeProvider.System))
            .Options);

    private static (InviteSpaceAdministratorHandler Invite, AcceptSpaceInvitationHandler Accept, RemoveSpaceAdministratorHandler Remove, SpaceAuthority Authority) Handlers(PlatformDbContext db)
    {
        var store = new SpaceAccessStore(db);
        var authority = new SpaceAuthority(db);
        return (new InviteSpaceAdministratorHandler(store, authority, TimeProvider.System),
            new AcceptSpaceInvitationHandler(store, TimeProvider.System),
            new RemoveSpaceAdministratorHandler(store, authority, TimeProvider.System),
            authority);
    }

    private async Task<(PlatformActorId Id, string Email)> SeedAsync(TenantId? tenant, string phone, string roleName)
    {
        await using var db = Db();
        var email = $"{Guid.NewGuid():N}@example.com";
        var user = tenant is { } space
            ? FlowOSUser.CreateTenantUser(AccountPhoneKey.Create(phone), space, email)
            : FlowOSUser.CreateTenantUser(AccountPhoneKey.Create(phone), TenantId.New(), email);
        if (tenant is null)
            user.ReleaseTenant(user.TenantId!.Value);

        user.NormalizedUserName = user.UserName!.ToUpperInvariant();
        user.NormalizedEmail = email.ToUpperInvariant();
        db.Users.Add(user);
        var role = await db.Roles.SingleOrDefaultAsync(r => r.Name == roleName);
        if (role is null)
        {
            role = new FlowOSRole(roleName) { NormalizedName = roleName.ToUpperInvariant() };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
        }

        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        return (new PlatformActorId(user.Id), email);
    }

    private async Task<(TenantId Space, PlatformActorId Owner)> SeedSpaceWithOwnerAsync(string phone)
    {
        var space = TenantId.New();
        var (owner, _) = await SeedAsync(space, phone, FlowOSRoles.Host);
        await using var db = Db();
        db.SpaceMembers.Add(SpaceMember.CreateOwner(space, owner, TimeProvider.System.GetUtcNow()));
        await db.SaveChangesAsync();
        return (space, owner);
    }

    [Fact]
    public async Task AnInvitedPerson_HoldsNothingUntilTheyAccept_ThenIsAHostOfTheSpace_AndRemovalTakesItAllBack()
    {
        var (space, owner) = await SeedSpaceWithOwnerAsync("+380671140001");
        var (teacher, teacherEmail) = await SeedAsync(null, "+380671140002", FlowOSRoles.Teacher);

        await using (var db = Db())
            await Handlers(db).Invite.HandleAsync(new InviteSpaceAdministratorCommand(space, owner, teacherEmail), default);

        await using (var db = Db())
        {
            var h = Handlers(db);
            Assert.False(await h.Authority.IsOwnerOrAdminAsync(teacher, space, default));
            Assert.Null((await db.Users.AsNoTracking().SingleAsync(u => u.Id == teacher.Value)).TenantId);
        }

        await using (var db = Db())
            await Handlers(db).Accept.HandleAsync(new AcceptSpaceInvitationCommand(space, teacher), default);

        await using (var db = Db())
        {
            var h = Handlers(db);
            Assert.True(await h.Authority.IsOwnerOrAdminAsync(teacher, space, default));
            Assert.False(await h.Authority.IsOwnerAsync(teacher, space, default));
            Assert.True(await h.Authority.IsOwnerAsync(owner, space, default));
            Assert.Equal(space, (await db.Users.AsNoTracking().SingleAsync(u => u.Id == teacher.Value)).TenantId);
            Assert.True(await (from ur in db.UserRoles
                               join r in db.Roles on ur.RoleId equals r.Id
                               where ur.UserId == teacher.Value && r.Name == FlowOSRoles.Host
                               select ur).AnyAsync());
        }

        await using (var db = Db())
            await Handlers(db).Remove.HandleAsync(new RemoveSpaceAdministratorCommand(space, owner, teacher), default);

        await using (var db = Db())
        {
            var h = Handlers(db);
            Assert.False(await h.Authority.IsOwnerOrAdminAsync(teacher, space, default));
            Assert.Null((await db.Users.AsNoTracking().SingleAsync(u => u.Id == teacher.Value)).TenantId);
            Assert.False(await (from ur in db.UserRoles
                                join r in db.Roles on ur.RoleId equals r.Id
                                where ur.UserId == teacher.Value && r.Name == FlowOSRoles.Host
                                select ur).AnyAsync());
            Assert.True(await h.Authority.IsOwnerOrAdminAsync(owner, space, default));
        }
    }

    [Fact]
    public async Task AnAdministrator_CannotInviteOrRemove_WithTheOwnerOnlyError()
    {
        var (space, owner) = await SeedSpaceWithOwnerAsync("+380671140003");
        var (admin, adminEmail) = await SeedAsync(null, "+380671140004", FlowOSRoles.Teacher);
        var (other, otherEmail) = await SeedAsync(null, "+380671140005", FlowOSRoles.Teacher);
        await using (var db = Db())
            await Handlers(db).Invite.HandleAsync(new InviteSpaceAdministratorCommand(space, owner, adminEmail), default);
        await using (var db = Db())
            await Handlers(db).Accept.HandleAsync(new AcceptSpaceInvitationCommand(space, admin), default);

        await using var act = Db();
        var h = Handlers(act);
        var invite = await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.Invite.HandleAsync(new InviteSpaceAdministratorCommand(space, admin, otherEmail), default));
        var remove = await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.Remove.HandleAsync(new RemoveSpaceAdministratorCommand(space, admin, owner), default));

        Assert.Equal(SpaceAccessErrors.OwnerOnly, invite.Message);
        Assert.Equal(SpaceAccessErrors.OwnerOnly, remove.Message);
        Assert.NotEqual(other, admin);
    }

    [Fact]
    public async Task ThePersonMustHaveAnAccount_AndNotARunSpaceOfTheirOwn()
    {
        var (space, owner) = await SeedSpaceWithOwnerAsync("+380671140006");
        var (_, foreignHostEmail) = await SeedAsync(TenantId.New(), "+380671140007", FlowOSRoles.Host);

        await using var db = Db();
        var h = Handlers(db);
        var unknown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.Invite.HandleAsync(new InviteSpaceAdministratorCommand(space, owner, "nobody@example.com"), default));
        var busy = await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.Invite.HandleAsync(new InviteSpaceAdministratorCommand(space, owner, foreignHostEmail), default));

        Assert.Equal(SpaceAccessErrors.PersonNotFound, unknown.Message);
        Assert.Equal(SpaceAccessErrors.PersonHasOwnSpace, busy.Message);
    }

    [Fact]
    public async Task TheOwner_IsNotRemoved_AndAPersonWithNoInvitationCannotAccept()
    {
        var (space, owner) = await SeedSpaceWithOwnerAsync("+380671140008");
        var (stranger, _) = await SeedAsync(null, "+380671140009", FlowOSRoles.Teacher);

        await using var db = Db();
        var h = Handlers(db);
        var removeOwner = await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.Remove.HandleAsync(new RemoveSpaceAdministratorCommand(space, owner, owner), default));
        var accept = await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.Accept.HandleAsync(new AcceptSpaceInvitationCommand(space, stranger), default));

        Assert.Equal("space_member.owner_cannot_be_removed", removeOwner.Message);
        Assert.Equal(SpaceAccessErrors.NotInvited, accept.Message);
    }

    // #13414 — the database holds one owner per space, so this is where the order of the two rows is proven.
    [Theory]
    [InlineData(true, "+380671140030", "+380671140031")]
    [InlineData(false, "+380671140032", "+380671140033")]
    public async Task TheSpaceChangesHands_WhenTheAdministratorAccepts_AndTheFormerOwnerStaysAnAdministrator(bool ownerHasARow, string ownerPhone, string adminPhone)
    {
        TenantId space;
        PlatformActorId owner;
        if (ownerHasARow)
        {
            (space, owner) = await SeedSpaceWithOwnerAsync(ownerPhone);
        }
        else
        {
            space = TenantId.New();
            (owner, _) = await SeedAsync(space, ownerPhone, FlowOSRoles.Host);
        }

        var (admin, adminEmail) = await SeedAsync(null, adminPhone, FlowOSRoles.Teacher);
        await InviteAndAcceptAsync(space, owner, admin, adminEmail);

        await using (var db = Db())
        {
            var store = new SpaceAccessStore(db);
            await new OfferSpaceOwnershipHandler(store, new SpaceAuthority(db), TimeProvider.System)
                .HandleAsync(new OfferSpaceOwnershipCommand(space, owner, admin), default);
        }

        await using (var db = Db())
            await new AcceptSpaceOwnershipHandler(new SpaceAccessStore(db), new SpaceAuthority(db), TimeProvider.System)
                .HandleAsync(new AcceptSpaceOwnershipCommand(space, admin), default);

        await using var check = Db();
        var authority = new SpaceAuthority(check);
        Assert.True(await authority.IsOwnerAsync(admin, space, default));
        Assert.False(await authority.IsOwnerAsync(owner, space, default));
        Assert.True(await authority.IsOwnerOrAdminAsync(owner, space, default));
    }

    private async Task InviteAndAcceptAsync(TenantId space, PlatformActorId owner, PlatformActorId admin, string adminEmail)
    {
        await using (var db = Db())
            await Handlers(db).Invite.HandleAsync(new InviteSpaceAdministratorCommand(space, owner, adminEmail), default);
        await using (var db = Db())
            await Handlers(db).Accept.HandleAsync(new AcceptSpaceInvitationCommand(space, admin), default);
    }

    private static ListSpaceAccessHandler ListHandler(PlatformDbContext db)
    {
        var authority = new SpaceAuthority(db);
        return new ListSpaceAccessHandler(new SpaceAccessStore(db), authority, authority);
    }

    [Fact]
    public async Task TheList_ShowsTheOwnerAndTheAdministrators_ToTheOwner_AndReadOnlyToAnAdministrator()
    {
        var (space, owner) = await SeedSpaceWithOwnerAsync("+380671140010");
        var (admin, adminEmail) = await SeedAsync(null, "+380671140011", FlowOSRoles.Teacher);
        await using (var db = Db())
            await Handlers(db).Invite.HandleAsync(new InviteSpaceAdministratorCommand(space, owner, adminEmail), default);
        await using (var db = Db())
            await Handlers(db).Accept.HandleAsync(new AcceptSpaceInvitationCommand(space, admin), default);

        await using var read = Db();
        var forOwner = await ListHandler(read).HandleAsync(new ListSpaceAccessQuery(space, owner), default);
        var forAdmin = await ListHandler(read).HandleAsync(new ListSpaceAccessQuery(space, admin), default);

        Assert.True(forOwner.ViewerIsOwner);
        Assert.False(forAdmin.ViewerIsOwner);
        Assert.Equal(2, forOwner.Members.Count);
        Assert.Contains(forOwner.Members, m => m.ActorId == owner && m.Role == SpaceRole.Owner);
        Assert.Contains(forOwner.Members, m => m.ActorId == admin && m.Role == SpaceRole.Administrator);
        Assert.Empty(forOwner.ImplicitOwners);
    }

    [Fact]
    public async Task ASpaceWithNoOwnerRow_ListsItsHostsAsOwners()
    {
        var space = TenantId.New();
        var (first, _) = await SeedAsync(space, "+380671140012", FlowOSRoles.Host);
        var (second, _) = await SeedAsync(space, "+380671140013", FlowOSRoles.Host);

        await using var read = Db();
        var list = await ListHandler(read).HandleAsync(new ListSpaceAccessQuery(space, first), default);

        Assert.Empty(list.Members);
        Assert.Equal(new[] { first.Value, second.Value }.Order(), list.ImplicitOwners.Select(a => a.Value).Order());
        Assert.True(list.ViewerIsOwner);
    }

    [Fact]
    public async Task APersonOutsideTheSpace_CannotReadItsList()
    {
        var (space, _) = await SeedSpaceWithOwnerAsync("+380671140014");
        var (stranger, _) = await SeedAsync(null, "+380671140015", FlowOSRoles.Teacher);

        await using var read = Db();
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ListHandler(read).HandleAsync(new ListSpaceAccessQuery(space, stranger), default));

        Assert.Equal(SpaceAccessErrors.NotAMember, refused.Message);
    }

    private async Task<List<string>> OutboxTypesOfAsync(TenantId space)
    {
        await using var db = Db();
        return await db.Database.SqlQuery<string>($"select event_type as \"Value\" from flowos.outbox_messages where tenant_id = {space.Value} order by sequence").ToListAsync();
    }

    [Fact]
    public async Task TheLifeOfAnInvitation_ReachesTheOutbox_InvitedThenAccepted_AndAWithdrawnOneIsOneToo()
    {
        var (space, owner) = await SeedSpaceWithOwnerAsync("+380671140020");
        var (accepted, acceptedEmail) = await SeedAsync(null, "+380671140021", FlowOSRoles.Teacher);
        var (withdrawn, withdrawnEmail) = await SeedAsync(null, "+380671140022", FlowOSRoles.Teacher);

        await using (var db = Db())
            await Handlers(db).Invite.HandleAsync(new InviteSpaceAdministratorCommand(space, owner, acceptedEmail), default);
        await using (var db = Db())
            await Handlers(db).Accept.HandleAsync(new AcceptSpaceInvitationCommand(space, accepted), default);
        await using (var db = Db())
            await Handlers(db).Invite.HandleAsync(new InviteSpaceAdministratorCommand(space, owner, withdrawnEmail), default);
        await using (var db = Db())
            await Handlers(db).Remove.HandleAsync(new RemoveSpaceAdministratorCommand(space, owner, withdrawn), default);

        var types = await OutboxTypesOfAsync(space);

        Assert.Equal(
            [typeof(FlowOS.Modules.Platform.Domain.Events.SpaceAdministratorInvited).FullName!, typeof(FlowOS.Modules.Platform.Domain.Events.SpaceInvitationAccepted).FullName!,
             typeof(FlowOS.Modules.Platform.Domain.Events.SpaceAdministratorInvited).FullName!, typeof(FlowOS.Modules.Platform.Domain.Events.SpaceInvitationWithdrawn).FullName!],
            types);
    }
}
