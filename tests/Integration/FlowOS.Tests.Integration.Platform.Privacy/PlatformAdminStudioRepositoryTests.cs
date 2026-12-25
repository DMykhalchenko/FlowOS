// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Audit;
using FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Tenants;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// #5978 — the cross-tenant studio reads, against a real database. The owner projection is the reason this
/// exists: EF/Npgsql could not translate <c>u.TenantId!.Value</c> nor an IN over a nullable value-converted
/// column, and a fake repository cannot fail that way — the first version of this repository passed every
/// unit test and threw on the first real request.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class PlatformAdminStudioRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-5978");

    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_studios_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .AddInterceptors(_interceptor)
            .Options;

    private PlatformDbContext Db() => new(Options());

    private async Task<TenantId> SeedStudioAsync(string name, string slug)
    {
        var id = new TenantId(Guid.NewGuid());
        await using var db = Db();
        db.Tenants.Add(Tenant.Create(id, name, slug));
        await db.SaveChangesAsync();
        return id;
    }

    private async Task SuspendAsync(TenantId id, string reason)
    {
        await using var db = Db();
        await new SuspendTenantHandler(new TenantRepository(db), new OperatorAuditTrail(new OperatorAuditRepository(db)))
            .HandleAsync(new SuspendTenantCommand(id, Operator, reason), default);
    }

    private async Task<Guid> SeedHostOwnerAsync(TenantId studio, string phone, string email)
    {
        await using var db = Db();
        var role = await db.Roles.SingleOrDefaultAsync(r => r.Name == FlowOSRoles.Host);
        if (role is null)
        {
            role = new FlowOSRole(FlowOSRoles.Host) { NormalizedName = FlowOSRoles.Host.ToUpperInvariant() };
            db.Roles.Add(role);
        }

        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create(phone), studio, email);
        user.NormalizedUserName = user.UserName!.ToUpperInvariant();
        user.NormalizedEmail = email.ToUpperInvariant();
        db.Users.Add(user);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        return user.Id;
    }

    [Fact]
    public async Task List_ReturnsEveryStatus_SuspendedFirst_WithCountsAcrossTheWholeSet()
    {
        var active = await SeedStudioAsync("Потік", $"potik-{Guid.NewGuid():N}"[..16]);
        var suspended = await SeedStudioAsync("Дзеркало", $"dzerkalo-{Guid.NewGuid():N}"[..16]);
        await SuspendAsync(suspended, "customer complaint");

        await using var db = Db();
        var page = await new PlatformAdminStudioRepository(db).ListAsync(null, 0, 50, null, null, default);

        Assert.Equal(TenantStatus.Suspended, page.Items[0].Status);
        Assert.Contains(page.Items, i => i.Id == active.Value && i.Status == TenantStatus.Active);
        Assert.Equal(1, page.CountsByStatus[TenantStatus.Suspended]);
        Assert.Equal(1, page.CountsByStatus[TenantStatus.Active]);
        Assert.Equal(2, page.TotalMatches);
    }

    [Fact]
    public async Task List_ASuspendedStudio_CarriesWhenItChanged_FromTheAuditTrail_AnActiveOneDoesNot()
    {
        var active = await SeedStudioAsync("Потік", $"potik-{Guid.NewGuid():N}"[..16]);
        var suspended = await SeedStudioAsync("Дзеркало", $"dzerkalo-{Guid.NewGuid():N}"[..16]);
        await SuspendAsync(suspended, "customer complaint");

        await using var db = Db();
        var page = await new PlatformAdminStudioRepository(db).ListAsync(null, 0, 50, null, null, default);

        Assert.NotNull(page.Items.Single(i => i.Id == suspended.Value).StatusSinceUtc);
        Assert.Null(page.Items.Single(i => i.Id == active.Value).StatusSinceUtc);
    }

    [Fact]
    public async Task List_CountsOwners_AndAStudioWithNoOwnerCountsZero_NotMissing()
    {
        var withOwner = await SeedStudioAsync("Потік", $"potik-{Guid.NewGuid():N}"[..16]);
        var without = await SeedStudioAsync("Ритм", $"rytm-{Guid.NewGuid():N}"[..16]);
        await SeedHostOwnerAsync(withOwner, "+380671234501", "olena@example.com");
        await SeedHostOwnerAsync(withOwner, "+380671234502", "second@example.com");

        await using var db = Db();
        var page = await new PlatformAdminStudioRepository(db).ListAsync(null, 0, 50, null, null, default);

        Assert.Equal(2, page.Items.Single(i => i.Id == withOwner.Value).OwnerCount);
        Assert.Equal(0, page.Items.Single(i => i.Id == without.Value).OwnerCount);
    }

    // #7555 (D34-S1) — the city is the studio's own address locality; the chips narrow by status or by the ids Platform's subscriptions name.
    [Fact]
    public async Task List_FindsAStudioByItsCity_ReturnsItOnTheRow_AndTheChipsNarrow()
    {
        var kyiv = await SeedStudioAsync("Простір дихання", $"dyh-{Guid.NewGuid():N}"[..16]);
        var lviv = await SeedStudioAsync("Студія Рух", $"rukh-{Guid.NewGuid():N}"[..16]);
        await using (var write = Db())
        {
            var tenant = await write.Tenants.SingleAsync(t => t.Id == kyiv);
            tenant.UpdateStudioSettings("owner@studio.com", "вул. Сагайдачного, 12", "Київ", null, null, Tenant.DefaultTimeZoneId, null, new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero));
            await write.SaveChangesAsync();
        }

        await SuspendAsync(lviv, "Non-payment of the plan");

        await using var db = Db();
        var repository = new PlatformAdminStudioRepository(db);

        var byCity = await repository.ListAsync("київ", 0, 50, null, null, default);
        var row = Assert.Single(byCity.Items);
        Assert.Equal(kyiv.Value, row.Id);
        Assert.Equal("Київ", row.City);

        Assert.Null((await repository.ListAsync("рух", 0, 50, null, null, default)).Items.Single().City);

        var suspended = await repository.ListAsync(null, 0, 50, TenantStatus.Suspended, null, default);
        Assert.Equal(lviv.Value, suspended.Items.Single().Id);

        var named = await repository.ListAsync(null, 0, 50, null, [kyiv.Value], default);
        Assert.Equal(kyiv.Value, named.Items.Single().Id);

        Assert.Empty((await repository.ListAsync(null, 0, 50, null, [], default)).Items);
    }

    [Fact]
    public async Task List_FindsAStudioBy_ItsName_ItsSlug_AndItsOwner()
    {
        var studio = await SeedStudioAsync("Дзеркало", $"mirror-{Guid.NewGuid():N}"[..16]);
        await SeedStudioAsync("Інша", $"other-{Guid.NewGuid():N}"[..16]);
        await SeedHostOwnerAsync(studio, "+380671234511", "olena.k@example.com");

        await using var db = Db();
        var repository = new PlatformAdminStudioRepository(db);

        Assert.Equal(studio.Value, (await repository.ListAsync("дзерк", 0, 50, null, null, default)).Items.Single().Id);
        Assert.Equal(studio.Value, (await repository.ListAsync("mirror", 0, 50, null, null, default)).Items.Single().Id);
        Assert.Equal(studio.Value, (await repository.ListAsync("olena.k@example.com", 0, 50, null, null, default)).Items.Single().Id);
        Assert.Equal(studio.Value, (await repository.ListAsync("+380671234511", 0, 50, null, null, default)).Items.Single().Id);
        Assert.Empty((await repository.ListAsync("nobody-at-all", 0, 50, null, null, default)).Items);
    }

    [Fact]
    public async Task ListOwners_MasksThePhoneAndTheEmail_AndNeverReturnsAnotherStudiosOwner()
    {
        var studio = await SeedStudioAsync("Потік", $"potik-{Guid.NewGuid():N}"[..16]);
        var other = await SeedStudioAsync("Ритм", $"rytm-{Guid.NewGuid():N}"[..16]);
        await SeedHostOwnerAsync(studio, "+380671234521", "mine@example.com");
        await SeedHostOwnerAsync(other, "+380671234522", "theirs@example.com");

        await using var db = Db();
        var owners = await new PlatformAdminStudioRepository(db).ListOwnersAsync(studio.Value, 20, default);

        var owner = Assert.Single(owners.Items);
        Assert.Equal("m•••@example.com", owner.Email);
        Assert.DoesNotContain("mine", owner.Email, StringComparison.Ordinal);
        Assert.DoesNotContain("1234521", owner.PhoneMasked!, StringComparison.Ordinal);
        Assert.Equal(1, owners.Total);
    }

    [Fact]
    public async Task ListStatusChanges_ReadsTheAuditTrail_NewestFirst_AndIsEmptyWhenNothingWasRecorded()
    {
        var changed = await SeedStudioAsync("Дзеркало", $"dzerkalo-{Guid.NewGuid():N}"[..16]);
        var untouched = await SeedStudioAsync("Потік", $"potik-{Guid.NewGuid():N}"[..16]);
        await SuspendAsync(changed, "repeated complaints");

        await using var db = Db();
        var repository = new PlatformAdminStudioRepository(db);

        var change = Assert.Single(await repository.ListStatusChangesAsync(changed.Value, 50, default));
        Assert.Equal("repeated complaints", change.Reason);
        Assert.Equal(Operator.Actor.Value, change.ActorId);
        Assert.Empty(await repository.ListStatusChangesAsync(untouched.Value, 50, default));
    }

    [Fact]
    public async Task Find_AnUnknownStudio_IsNull()
    {
        await using var db = Db();
        Assert.Null(await new PlatformAdminStudioRepository(db).FindAsync(Guid.NewGuid(), default));
    }

    /// <summary>#5990's metrics page — the same GROUP BY <see cref="ListAsync"/> already computes for its
    /// header, exposed on its own, against a real database.</summary>
    [Fact]
    public async Task CountByStatus_CountsEveryStudioInThisDatabase_GroupedByItsStatus()
    {
        var active = await SeedStudioAsync("Активна", $"active-{Guid.NewGuid():N}"[..16]);
        var suspended = await SeedStudioAsync("Призупинена", $"suspended-{Guid.NewGuid():N}"[..16]);
        await SeedStudioAsync("Ще активна", $"active2-{Guid.NewGuid():N}"[..16]);
        await SuspendAsync(suspended, "repeated complaints");
        _ = active;

        await using var db = Db();
        var counts = await new PlatformAdminStudioRepository(db).CountByStatusAsync(default);

        Assert.Equal(2, counts[TenantStatus.Active]);
        Assert.Equal(1, counts[TenantStatus.Suspended]);
        Assert.False(counts.ContainsKey(TenantStatus.Deactivated));
    }
}
