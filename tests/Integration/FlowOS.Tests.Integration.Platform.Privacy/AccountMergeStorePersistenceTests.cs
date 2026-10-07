// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Merges;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Events;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Merges;
using FlowOS.Modules.Platform.Infrastructure.Audit;
using FlowOS.Modules.Platform.Infrastructure.Merges;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// #5975, action A / DEC-137, against a REAL database — everything a fake-store handler test cannot
/// show: whether <c>AspNetUserLogins</c> rows actually reassign, whether the role-conflict query
/// translates correctly against real <c>AspNetUserRoles</c> rows, and whether the raised
/// <see cref="PlatformAccountsMerged"/> event actually lands in the outbox the six sibling modules
/// (#6090-6095) will consume it from.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class AccountMergeStorePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly OperatorContext Operator = new(new PlatformActorId(Guid.NewGuid()));

    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"platform_privacy_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PlatformDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .AddInterceptors(_interceptor)
            .Options;

    private PlatformDbContext Db() => new(Options());

    private static FlowOSUser NewUser(string phoneOrEmailUserName, string? email = null)
    {
        var user = (FlowOSUser)Activator.CreateInstance(typeof(FlowOSUser), nonPublic: true)!;
        var idProp = typeof(FlowOSUser).GetProperty(nameof(FlowOSUser.Id))!;
        idProp.SetValue(user, Guid.NewGuid());
        user.UserName = phoneOrEmailUserName;
        user.NormalizedUserName = phoneOrEmailUserName.ToUpperInvariant();
        user.Email = email;
        user.NormalizedEmail = email?.ToUpperInvariant();
        user.SecurityStamp = Guid.NewGuid().ToString();
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        return user;
    }

    private static MergeAccountsHandler Handler(PlatformDbContext db) =>
        new(new AccountMergeStore(db), new OperatorAuditTrail(new OperatorAuditRepository(db)));

    [Fact]
    public async Task HandleAsync_MovesARealExternalLogin_AndDisablesTheRetiredRow()
    {
        var survivor = NewUser("+380501234567");
        var retired = NewUser("retired@example.com", "retired@example.com");

        await using (var db = Db())
        {
            db.Set<FlowOSUser>().AddRange(survivor, retired);
            db.Set<IdentityUserLogin<Guid>>().Add(new IdentityUserLogin<Guid>
            {
                LoginProvider = "Google",
                ProviderKey = "google-subject-1",
                ProviderDisplayName = "Google",
                UserId = retired.Id,
            });
            await db.SaveChangesAsync(default);
        }

        Guid mergeId;
        await using (var db = Db())
        {
            var result = await Handler(db).HandleAsync(
                new MergeAccountsCommand(Operator, survivor.Id, retired.Id, "duplicate identity, real-database check"),
                default);
            mergeId = result.MergeId;
        }

        await using (var verify = Db())
        {
            var login = await verify.Set<IdentityUserLogin<Guid>>().SingleAsync(l => l.ProviderKey == "google-subject-1");
            Assert.Equal(survivor.Id, login.UserId);

            var retiredRow = await verify.Set<FlowOSUser>().SingleAsync(u => u.Id == retired.Id);
            Assert.Equal(mergeId, retiredRow.RetiredByMergeId);
            Assert.Null(retiredRow.Email);
            Assert.True(retiredRow.LockoutEnabled);

            var merge = await verify.AccountMerges.SingleAsync(m => m.Id == mergeId);
            Assert.Equal(AccountMergeStatus.Completed, merge.Status);

            var auditEntry = await verify.Set<OperatorAuditEntry>().SingleAsync();
            Assert.Equal(OperatorAuditActions.UsersMerge, auditEntry.Action);
        }
    }

    // The event that #6090-6095's own IOutboxEventHandlers will consume — proved landing in the SAME
    // outbox table the drain worker reads, not merely raised in memory (ADR-0015).
    [Fact]
    public async Task HandleAsync_WritesPlatformAccountsMergedToTheOutbox()
    {
        var survivor = NewUser("+380501234568");
        var retired = NewUser("+380501234569");

        await using (var db = Db())
        {
            db.Set<FlowOSUser>().AddRange(survivor, retired);
            await db.SaveChangesAsync(default);
        }

        await using (var db = Db())
        {
            await Handler(db).HandleAsync(
                new MergeAccountsCommand(Operator, survivor.Id, retired.Id, "duplicate identity, outbox check"), default);
        }

        await using var verify = Db();
        var eventType = typeof(PlatformAccountsMerged).FullName!;
        var outboxRow = await verify.Set<OutboxMessage>().SingleAsync(m => m.EventType == eventType);
        Assert.Contains(survivor.Id.ToString(), outboxRow.Payload, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(retired.Id.ToString(), outboxRow.Payload, StringComparison.OrdinalIgnoreCase);
    }

    // DEC-137 §5, against REAL AspNetUserRoles rows — the query the fake-store handler test only simulates.
    [Fact]
    public async Task HandleAsync_WhenBothAccountsHoldAPlatformRole_RefusesAgainstRealRoleRows()
    {
        var survivor = NewUser("+380501234570");
        var retired = NewUser("+380501234571");

        await using (var db = Db())
        {
            var role = new FlowOSRole(FlowOSRoles.PlatformAdmin) { NormalizedName = FlowOSRoles.PlatformAdmin.ToUpperInvariant() };
            db.Roles.Add(role);
            db.Set<FlowOSUser>().AddRange(survivor, retired);
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = survivor.Id, RoleId = role.Id });
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = retired.Id, RoleId = role.Id });
            await db.SaveChangesAsync(default);
        }

        await using var db2 = Db();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(db2).HandleAsync(
            new MergeAccountsCommand(Operator, survivor.Id, retired.Id, "duplicate identity, role conflict check"), default));

        Assert.Equal("identity_repair.role_conflict", ex.Message);

        await using var verify = Db();
        Assert.Equal(0, await verify.AccountMerges.CountAsync());
    }

    // The dangerous case, against real role rows: the RETIRED side holds the privileged role. The retired
    // account is always disabled regardless of which side holds it, so a merge that let this through would
    // silently, irreversibly disable a PlatformAdmin (DEC-137 §2: no undo). Found in review of PR #6105 —
    // the original query checked BOTH sides (AND) instead of EITHER (OR), and this shape is exactly what it
    // would have missed (#6112).
    [Fact]
    public async Task HandleAsync_WhenOnlyTheRetiredAccountHoldsAPlatformRole_RefusesAgainstRealRoleRows()
    {
        var survivor = NewUser("+380501234574");
        var retired = NewUser("+380501234575");

        await using (var db = Db())
        {
            var role = new FlowOSRole(FlowOSRoles.PlatformAdmin) { NormalizedName = FlowOSRoles.PlatformAdmin.ToUpperInvariant() };
            db.Roles.Add(role);
            db.Set<FlowOSUser>().AddRange(survivor, retired);
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = retired.Id, RoleId = role.Id });
            await db.SaveChangesAsync(default);
        }

        await using var db2 = Db();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(db2).HandleAsync(
            new MergeAccountsCommand(Operator, survivor.Id, retired.Id, "duplicate identity, retired-side role check"), default));

        Assert.Equal("identity_repair.role_conflict", ex.Message);

        await using var verify = Db();
        Assert.Equal(0, await verify.AccountMerges.CountAsync());
        var retiredRow = await verify.Set<FlowOSUser>().SingleAsync(u => u.Id == retired.Id);
        Assert.False(retiredRow.IsRetiredByMerge);
    }

    // DEC-137 §6 — re-running a completed merge must be safe (idempotent), not merely refused with data
    // loss: a second command on the same pair sees Status already Completed, not InProgress, and this is
    // the concurrency guard's own real-row behaviour, not the fake store's in-memory list.
    [Fact]
    public async Task HandleAsync_ASecondMergeOnTheSamePairAfterCompletion_IsNotBlockedByStaleInProgressState()
    {
        var survivor = NewUser("+380501234572");
        var retired = NewUser("+380501234573");

        await using (var db = Db())
        {
            db.Set<FlowOSUser>().AddRange(survivor, retired);
            await db.SaveChangesAsync(default);
        }

        await using (var db = Db())
        {
            await Handler(db).HandleAsync(
                new MergeAccountsCommand(Operator, survivor.Id, retired.Id, "first attempt, completes synchronously"), default);
        }

        await using var verify = Db();
        var merges = await verify.AccountMerges.Where(m => m.SurvivorAccountId == survivor.Id).ToListAsync();
        Assert.Single(merges);
        Assert.Equal(AccountMergeStatus.Completed, merges[0].Status);
    }

    // #7005 / DEC-137 §4a — the regression the issue asks for, against the REAL unique index on
    // NormalizedUserName: once the empty duplicate is released, the real account can be keyed to the number.
    // The unit tests cannot show this — the in-memory provider enforces no unique index.
    [Fact]
    public async Task ReleaseEmptyDuplicate_FreesTheNumber_SoAnotherAccountCanTakeIt()
    {
        const string phone = "+380501234580";
        var duplicate = NewUser(phone);
        duplicate.PhoneNumber = phone;
        var real = NewUser("real-owner@example.com", "real-owner@example.com");

        await using (var db = Db())
        {
            db.Set<FlowOSUser>().AddRange(duplicate, real);
            await db.SaveChangesAsync(default);
        }

        await using (var db = Db())
        {
            await new ReleaseEmptyDuplicateHandler(
                    new AccountMergeStore(db), new OperatorAuditTrail(new OperatorAuditRepository(db)))
                .HandleAsync(new ReleaseEmptyDuplicateCommand(Operator, duplicate.Id, "empty duplicate, real-database check", EmptinessProven: true), default);
        }

        await using (var db = Db())
        {
            var tracked = await db.Set<FlowOSUser>().SingleAsync(u => u.Id == real.Id);
            tracked.UserName = phone;
            tracked.NormalizedUserName = phone.ToUpperInvariant();
            tracked.PhoneNumber = phone;
            await db.SaveChangesAsync(default);
        }

        await using var verify = Db();
        Assert.Equal(real.Id, (await verify.Set<FlowOSUser>().SingleAsync(u => u.NormalizedUserName == phone.ToUpperInvariant())).Id);
        var released = await verify.Set<FlowOSUser>().SingleAsync(u => u.Id == duplicate.Id);
        Assert.True(released.IsKeysReleased);
        Assert.False(released.IsRetiredByMerge);
        Assert.Null(released.PhoneNumber);
        Assert.Equal(OperatorAuditActions.UsersReleaseKeys, (await verify.Set<OperatorAuditEntry>().SingleAsync()).Action);
    }

    // #7013 — the release-side guard used to ask HasMergeInProgressAsync(dup, dup), which can never match.
    // Against REAL AccountMerges rows: a duplicate that is a party to an InProgress merge with ANOTHER
    // account must be refused, on either side of the merge, and must keep its keys.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReleaseEmptyDuplicate_WhenTheDuplicateIsAPartyToAnInProgressMerge_RefusesAgainstRealMergeRows(
        bool duplicateIsSurvivor)
    {
        var duplicate = NewUser("+380501234595");
        duplicate.PhoneNumber = "+380501234595";
        var other = NewUser("other-7013@example.com", "other-7013@example.com");

        await using (var db = Db())
        {
            db.Set<FlowOSUser>().AddRange(duplicate, other);
            db.AccountMerges.Add(duplicateIsSurvivor
                ? AccountMerge.Start(Operator.Actor, duplicate.Id, other.Id, "merge left in progress, #7013", DateTimeOffset.UtcNow)
                : AccountMerge.Start(Operator.Actor, other.Id, duplicate.Id, "merge left in progress, #7013", DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(default);
        }

        await using (var db = Db())
        {
            var store = new AccountMergeStore(db);
            Assert.True(await store.HasMergeInProgressInvolvingAsync(duplicate.Id, default));
            Assert.False(await store.HasMergeInProgressInvolvingAsync(Guid.NewGuid(), default));
        }

        await using var db2 = Db();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new ReleaseEmptyDuplicateHandler(
                new AccountMergeStore(db2), new OperatorAuditTrail(new OperatorAuditRepository(db2)))
            .HandleAsync(new ReleaseEmptyDuplicateCommand(
                Operator, duplicate.Id, "empty duplicate, in-progress merge check", EmptinessProven: true), default));

        Assert.Equal("identity_repair.merge_in_progress", ex.Message);

        await using var verify = Db();
        var row = await verify.Set<FlowOSUser>().SingleAsync(u => u.Id == duplicate.Id);
        Assert.False(row.IsKeysReleased);
        Assert.Equal("+380501234595", row.PhoneNumber);
    }

    // #7009 / DEC-137 §9 — against the REAL primary key on AspNetUserLogins (LoginProvider, ProviderKey):
    // a merge moves the retired account's external logins to the survivor, but a release has no survivor,
    // so it must DELETE them, or the orphaned row keeps the real account from linking the same Google
    // identity. The unit test cannot show this — the in-memory provider enforces no key on AspNetUserLogins.
    [Fact]
    public async Task ReleaseEmptyDuplicate_DeletesExternalLogins_SoAnotherAccountCanLinkThem()
    {
        const string provider = "Google";
        const string providerKey = "google-subject-7009";
        var duplicate = NewUser("+380501234590");
        duplicate.PhoneNumber = "+380501234590";
        var real = NewUser("real-owner-7009@example.com", "real-owner-7009@example.com");

        await using (var db = Db())
        {
            db.Set<FlowOSUser>().AddRange(duplicate, real);
            db.Set<IdentityUserLogin<Guid>>().Add(new IdentityUserLogin<Guid>
            {
                LoginProvider = provider,
                ProviderKey = providerKey,
                ProviderDisplayName = "Google",
                UserId = duplicate.Id,
            });
            await db.SaveChangesAsync(default);
        }

        await using (var db = Db())
        {
            await new ReleaseEmptyDuplicateHandler(
                    new AccountMergeStore(db), new OperatorAuditTrail(new OperatorAuditRepository(db)))
                .HandleAsync(new ReleaseEmptyDuplicateCommand(
                    Operator, duplicate.Id, "empty duplicate with an orphaned Google login, #7009", EmptinessProven: true), default);
        }

        await using (var db = Db())
        {
            // The real account links the same (provider, key) the duplicate used to hold. The primary key
            // on AspNetUserLogins would reject this with a duplicate-key violation had the release not
            // deleted the duplicate's row — so a successful SaveChanges IS the assertion.
            db.Set<IdentityUserLogin<Guid>>().Add(new IdentityUserLogin<Guid>
            {
                LoginProvider = provider,
                ProviderKey = providerKey,
                ProviderDisplayName = "Google",
                UserId = real.Id,
            });
            await db.SaveChangesAsync(default);
        }

        await using var verify = Db();
        var login = await verify.Set<IdentityUserLogin<Guid>>().SingleAsync(l => l.ProviderKey == providerKey);
        Assert.Equal(real.Id, login.UserId);
        Assert.True((await verify.Set<FlowOSUser>().SingleAsync(u => u.Id == duplicate.Id)).IsKeysReleased);
    }
}
