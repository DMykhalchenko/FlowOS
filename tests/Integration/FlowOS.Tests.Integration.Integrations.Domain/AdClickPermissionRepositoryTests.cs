// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Integrations.Infrastructure.AdsConversions;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Integrations.Domain;

/// <summary>
/// #13976 — visitors' permissions against a real database: the migration has both tables, a row is read only under its own owner, and both
/// deletions — by term and by owner — take exactly what they name.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(IntegrationsPostgresCollection.Name)]
public sealed class AdClickPermissionRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"int_ads_click_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private IntegrationsDbContext Db() => new(new DbContextOptionsBuilder<IntegrationsDbContext>().UseNpgsql(_connectionString).Options);

    private async Task GiveAsync(AdClickPermission permission, DateTimeOffset at)
    {
        await using var db = Db();
        var repository = new AdClickPermissionRepository(db);
        permission.Give(MetaClickMark.FromClick("click", at), "Mozilla/5.0", at);
        repository.Add(permission);
        await repository.SaveChangesAsync(default);
    }

    private async Task<AdClickPermission?> FindAsync(AdsRecipient recipient, Guid visitor)
    {
        await using var db = Db();
        return await new AdClickPermissionRepository(db).FindAsync(recipient, visitor, default);
    }

    [Fact]
    public async Task ARowIsReadOnlyUnderItsOwnOwner()
    {
        var visitor = Guid.NewGuid();
        var space = TenantId.New();
        var teacher = PlatformActorId.New();
        await GiveAsync(SpaceAdClickPermission.Of(space, visitor), Now);

        Assert.NotNull(await FindAsync(new AdsRecipient.Space(space), visitor));
        Assert.Null(await FindAsync(new AdsRecipient.Space(TenantId.New()), visitor));
        Assert.Null(await FindAsync(new AdsRecipient.Teacher(teacher), visitor));
        Assert.Null(await FindAsync(new AdsRecipient.Space(space), Guid.NewGuid()));
    }

    [Fact]
    public async Task ABrowser_SeesItsOwnPermissionsInForce_OfSpacesAndTeachers()
    {
        var visitor = Guid.NewGuid();
        var (space, teacher) = (TenantId.New(), PlatformActorId.New());
        await GiveAsync(SpaceAdClickPermission.Of(space, visitor), Now);
        await GiveAsync(TeacherAdClickPermission.Of(teacher, visitor), Now);
        await GiveAsync(SpaceAdClickPermission.Of(TenantId.New(), visitor), Now - AdClickPermission.Lifetime);
        await GiveAsync(SpaceAdClickPermission.Of(space, Guid.NewGuid()), Now);

        await using var db = Db();
        var kept = await new AdClickPermissionRepository(db).ListCurrentAsync(visitor, Now, default);

        Assert.Equal(2, kept.Count);
        Assert.Equal(space, Assert.Single(kept.OfType<SpaceAdClickPermission>()).TenantId);
        Assert.Equal(teacher, Assert.Single(kept.OfType<TeacherAdClickPermission>()).ActorId);
    }

    [Fact]
    public async Task TheSweep_TakesOnlyWhatIsPastItsTerm()
    {
        var visitor = Guid.NewGuid();
        var (old, fresh) = (TenantId.New(), TenantId.New());
        var teacher = PlatformActorId.New();
        await GiveAsync(SpaceAdClickPermission.Of(old, visitor), Now.AddDays(-7));
        await GiveAsync(TeacherAdClickPermission.Of(teacher, visitor), Now.AddDays(-8));
        await GiveAsync(SpaceAdClickPermission.Of(fresh, visitor), Now.AddDays(-6));

        await using (var db = Db())
            Assert.Equal(2, await new AdClickPermissionRepository(db).DeleteExpiredAsync(Now, default));

        Assert.Null(await FindAsync(new AdsRecipient.Space(old), visitor));
        Assert.Null(await FindAsync(new AdsRecipient.Teacher(teacher), visitor));
        Assert.NotNull(await FindAsync(new AdsRecipient.Space(fresh), visitor));
    }

    [Fact]
    public async Task AfterASending_OnlyThePermissionThatWasUsedGoes()
    {
        var visitor = Guid.NewGuid();
        var space = TenantId.New();
        var teacher = PlatformActorId.New();
        await GiveAsync(SpaceAdClickPermission.Of(space, visitor), Now);
        await GiveAsync(TeacherAdClickPermission.Of(teacher, visitor), Now);
        var used = await FindAsync(new AdsRecipient.Space(space), visitor);

        // The visitor came by another ad meanwhile and allowed it anew.
        await using (var db = Db())
        {
            var repository = new AdClickPermissionRepository(db);
            (await repository.FindAsync(new AdsRecipient.Space(space), visitor, default))!.Give(MetaClickMark.FromClick("second", Now.AddHours(1)), "Mozilla/5.0", Now.AddHours(1));
            await repository.SaveChangesAsync(default);
            await repository.DeleteUsedAsync(used!, default);
        }

        var renewed = await FindAsync(new AdsRecipient.Space(space), visitor);
        Assert.NotNull(renewed);
        await using (var db = Db())
            await new AdClickPermissionRepository(db).DeleteUsedAsync(renewed, default);
        Assert.Null(await FindAsync(new AdsRecipient.Space(space), visitor));
        Assert.NotNull(await FindAsync(new AdsRecipient.Teacher(teacher), visitor));
    }

    [Fact]
    public async Task DeletingAnOwnersRows_LeavesEveryoneElses()
    {
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        var space = TenantId.New();
        var (gone, stays) = (PlatformActorId.New(), PlatformActorId.New());
        await GiveAsync(TeacherAdClickPermission.Of(gone, first), Now);
        await GiveAsync(TeacherAdClickPermission.Of(gone, second), Now);
        await GiveAsync(TeacherAdClickPermission.Of(stays, first), Now);
        await GiveAsync(SpaceAdClickPermission.Of(space, first), Now);

        await using (var db = Db())
            await new AdClickPermissionRepository(db).DeleteAllForAsync(new AdsRecipient.Teacher(gone), default);

        Assert.Null(await FindAsync(new AdsRecipient.Teacher(gone), first));
        Assert.Null(await FindAsync(new AdsRecipient.Teacher(gone), second));
        Assert.NotNull(await FindAsync(new AdsRecipient.Teacher(stays), first));
        Assert.NotNull(await FindAsync(new AdsRecipient.Space(space), first));
    }
}
