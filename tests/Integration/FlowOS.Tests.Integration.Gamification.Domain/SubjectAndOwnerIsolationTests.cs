using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Gamification.Domain;

// DEC-154 items 1–3 and DEC-248 item 4 — a CRM ClientId and a PlatformActorId share one subject_id column, and a
// studio's TenantId and a teacher's PlatformActorId share rewards.owner_id. The tests below use ONE Guid in both
// roles: that is the ADR-0019 collision case, and only a real database can show a predicate that forgot the kind.
[Trait("Category", "RequiresContainer")]
[Collection(GamificationPostgresCollection.Name)]
public sealed class SubjectAndOwnerIsolationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string PreviousMigration = "20260608212432_AddPointsRewardsAndGrants";
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"gamification_isolation_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private GamificationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<GamificationDbContext>().UseNpgsql(_connectionString).Options);

    private async Task MigrateAsync()
    {
        await using var ctx = NewContext();
        await ctx.Database.MigrateAsync();
    }

    private async Task SaveAsync(params object[] aggregates)
    {
        await using var ctx = NewContext();
        foreach (var aggregate in aggregates)
            ctx.Add(aggregate);
        await ctx.SaveChangesAsync();
    }

    private static Achievement Unlocked(TenantId? tenant, GamificationSubject subject, AchievementType type = AchievementType.FirstBooking)
    {
        var a = Achievement.Create(tenant, subject, type);
        a.Unlock("trigger:1", Now);
        return a;
    }

    [Fact]
    public async Task OneGuid_AsAClientAndAsAnActor_AreTwoSubjects_ThatNoReadConfuses()
    {
        await MigrateAsync();
        var shared = Guid.NewGuid();
        var tenant = TenantId.New();
        var asClient = GamificationSubject.OfClient(shared);
        var asActor = GamificationSubject.OfActor(PlatformActorId.From(shared));
        var clientAchievement = Unlocked(tenant, asClient);
        var actorAchievement = Unlocked(null, asActor);
        // The SAME source for two subjects: since DEC-154 item 3 the key includes the subject, so neither collides.
        var clientPoints = PointTransaction.Award(tenant, asClient, 10, "step:1", "r", Now);
        var actorPoints = PointTransaction.Award(null, asActor, 40, "step:1", "r", Now);
        await SaveAsync(clientAchievement, actorAchievement, clientPoints, actorPoints);

        await using var ctx = NewContext();
        var achievements = new AchievementRepository(ctx);
        var points = new PointTransactionRepository(ctx);

        Assert.Equal(clientAchievement.Id, Assert.Single(await achievements.GetBySubjectAsync(tenant, asClient, 0, 10, CancellationToken.None)).Id);
        Assert.Equal(actorAchievement.Id, Assert.Single(await achievements.GetBySubjectAsync(null, asActor, 0, 10, CancellationToken.None)).Id);
        Assert.Empty(await achievements.GetBySubjectAsync(null, asClient, 0, 10, CancellationToken.None));
        Assert.Empty(await achievements.GetBySubjectAsync(tenant, asActor, 0, 10, CancellationToken.None));
        Assert.Equal(actorAchievement.Id, (await achievements.FindAsync(null, asActor, AchievementType.FirstBooking, CancellationToken.None))?.Id);
        Assert.Equal(1, await achievements.CountBySubjectAsync(null, asActor, CancellationToken.None));

        Assert.Equal(10, await points.GetBalanceAsync(tenant, asClient, CancellationToken.None));
        Assert.Equal(40, await points.GetBalanceAsync(null, asActor, CancellationToken.None));
        Assert.Equal(0, await points.GetBalanceAsync(tenant, asActor, CancellationToken.None));
        Assert.Equal(0, await points.GetBalanceAsync(null, asClient, CancellationToken.None));
        Assert.True(await points.ExistsBySourceAsync(null, asActor, "step:1", CancellationToken.None));
        Assert.False(await points.ExistsBySourceAsync(tenant, asActor, "step:1", CancellationToken.None));

        // The studio's leaderboard ranks its own clients only: the teacher's actor row has no tenant.
        var board = Assert.Single(await points.GetLeaderboardAsync(tenant, 10, CancellationToken.None));
        Assert.Equal(shared, board.ClientId);
        Assert.Equal(10, board.Points);

        var reloaded = await achievements.FindAsync(null, asActor, AchievementType.FirstBooking, CancellationToken.None);
        Assert.NotNull(reloaded);
        Assert.Null(reloaded.TenantId);
        Assert.Equal(asActor, reloaded.Subject);
    }

    [Fact]
    public async Task TheUniqueIndex_TreatsTwoNullTenantsAsEqual_ForAnActor()
    {
        await MigrateAsync();
        var actor = GamificationSubject.OfActor(PlatformActorId.New());
        await SaveAsync(Unlocked(null, actor));

        // A plain unique index would let a second (NULL, actor, type) row in: every teacher row has tenant_id NULL.
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(Unlocked(null, actor)));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(ex.InnerException).SqlState);

        await SaveAsync(PointTransaction.Award(null, actor, 5, "once", "r", Now));
        var dup = await Assert.ThrowsAsync<DbUpdateException>(
            () => SaveAsync(PointTransaction.Award(null, actor, 5, "once", "r", Now)));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(dup.InnerException).SqlState);
    }

    [Theory]
    [InlineData("Client", false)]
    [InlineData("PlatformActor", true)]
    public async Task CheckConstraint_RejectsATenantThatDoesNotMatchTheSubjectKind(string kind, bool withTenant)
    {
        await MigrateAsync();
        await using var ctx = NewContext();
        // 'Client' with no tenant, and 'PlatformActor' with a tenant, are the two refused pairings.
        Guid? tenant = withTenant ? Guid.NewGuid() : null;
        var id = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var rewardId = Guid.NewGuid();

        var achievement = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlAsync(
            $"INSERT INTO gamification.achievements (id, tenant_id, subject_kind, subject_id, type, is_unlocked) VALUES ({id}, {tenant}, {kind}, {subject}, 1, false)"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, achievement.SqlState);

        var points = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlAsync(
            $"INSERT INTO gamification.point_transactions (id, tenant_id, subject_kind, subject_id, delta, source, reason, occurred_at) VALUES ({id}, {tenant}, {kind}, {subject}, 1, 's', 'r', now())"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, points.SqlState);

        var grant = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlAsync(
            $"INSERT INTO gamification.reward_grants (id, tenant_id, subject_kind, subject_id, reward_id, points_spent, source, granted_at) VALUES ({id}, {tenant}, {kind}, {subject}, {rewardId}, 0, 's', now())"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, grant.SqlState);
    }

    [Fact]
    public async Task CheckConstraint_HoldsTheRewardOwnerRule()
    {
        await MigrateAsync();
        await using var ctx = NewContext();

        // A studio reward whose tenant is not its owner, and a teacher's reward that carries a tenant.
        var wrongTenant = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlRawAsync(
            "INSERT INTO gamification.rewards (id, tenant_id, owner_kind, owner_id, name, point_cost, is_active) "
            + "VALUES ({0}, {1}, 'Studio', {2}, 'n', 1, true)",
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
        Assert.Equal(PostgresErrorCodes.CheckViolation, wrongTenant.SqlState);

        var teacherWithTenant = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlRawAsync(
            "INSERT INTO gamification.rewards (id, tenant_id, owner_kind, owner_id, name, point_cost, is_active) "
            + "VALUES ({0}, {1}, 'Practitioner', {2}, 'n', 1, true)",
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
        Assert.Equal(PostgresErrorCodes.CheckViolation, teacherWithTenant.SqlState);
    }

    [Fact]
    public async Task OneGuid_AsAStudioAndAsATeacher_OwnsTwoDistinctRewards()
    {
        await MigrateAsync();
        var shared = Guid.NewGuid();
        var studio = RewardOwner.Studio(new TenantId(shared));
        var teacher = RewardOwner.Practitioner(PlatformActorId.From(shared));
        var studioReward = Reward.Create(studio, "Free class", 100);
        var teacherReward = Reward.Create(teacher, "Badge", 0);
        await SaveAsync(studioReward, teacherReward);

        await using var ctx = NewContext();
        var rewards = new RewardRepository(ctx);

        Assert.Equal(studioReward.Id, (await rewards.FindAsync(new TenantId(shared), studioReward.Id, CancellationToken.None))?.Id);
        Assert.Equal(teacherReward.Id, (await rewards.FindAsync(null, teacherReward.Id, CancellationToken.None))?.Id);
        Assert.Null(await rewards.FindAsync(null, studioReward.Id, CancellationToken.None));
        Assert.Null(await rewards.FindAsync(new TenantId(shared), teacherReward.Id, CancellationToken.None));
        Assert.Equal(studioReward.Id, Assert.Single(await rewards.GetActiveAsync(new TenantId(shared), CancellationToken.None)).Id);

        var reloaded = await rewards.FindAsync(null, teacherReward.Id, CancellationToken.None);
        Assert.NotNull(reloaded);
        Assert.Null(reloaded.TenantId);
        Assert.Equal(teacher, reloaded.Owner);
    }

    [Fact]
    public async Task AwardPoints_IsIdempotentPerSubject_NotPerSource()
    {
        await MigrateAsync();
        var tenant = TenantId.New();
        var client = GamificationSubject.OfClient(Guid.NewGuid());
        var actor = GamificationSubject.OfActor(PlatformActorId.New());

        async Task AwardAsync(TenantId? t, GamificationSubject s)
        {
            await using var ctx = NewContext();
            await new AwardPointsHandler(new PointTransactionRepository(ctx))
                .HandleAsync(new AwardPointsCommand(t, s, 20, "attendance:42", "x"), CancellationToken.None);
        }

        await AwardAsync(null, actor);
        await AwardAsync(null, actor);
        await AwardAsync(tenant, client);

        await using var read = NewContext();
        var points = new PointTransactionRepository(read);
        Assert.Equal(20, await points.GetBalanceAsync(null, actor, CancellationToken.None));
        Assert.Equal(20, await points.GetBalanceAsync(tenant, client, CancellationToken.None));
    }

    [Fact]
    public async Task ATeachersReward_IsGrantableToHerStudent_AndNotFoundInAStudiosScope()
    {
        await MigrateAsync();
        var teacher = PlatformActorId.New();
        var studentActor = PlatformActorId.New();
        var student = GamificationSubject.OfActor(studentActor);
        var studentFact = new FixedStudentFact((teacher, studentActor));
        var tenant = TenantId.New();
        var someClient = GamificationSubject.OfClient(Guid.NewGuid());
        var reward = Reward.Create(RewardOwner.Practitioner(teacher), "Badge", 10);
        await SaveAsync(reward);

        await using (var ctx = NewContext())
        {
            await new AwardPointsHandler(new PointTransactionRepository(ctx))
                .HandleAsync(new AwardPointsCommand(null, student, 20, "seed:1", "x"), CancellationToken.None);
        }

        await using (var ctx = NewContext())
        {
            await new GrantRewardHandler(new RewardRepository(ctx), new RewardGrantRepository(ctx), new PointTransactionRepository(ctx), [studentFact])
                .HandleAsync(new GrantRewardCommand(null, student, reward.Id, "badge:1"), CancellationToken.None);
        }

        await using var read = NewContext();
        Assert.True(await new RewardGrantRepository(read).ExistsBySourceAsync(null, student, "badge:1", CancellationToken.None));
        Assert.Equal(10, await new PointTransactionRepository(read).GetBalanceAsync(null, student, CancellationToken.None));

        // A studio's client cannot reach a teacher's reward: it is «not available», not «forbidden» — it does not leak.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await using var ctx = NewContext();
            await new GrantRewardHandler(new RewardRepository(ctx), new RewardGrantRepository(ctx), new PointTransactionRepository(ctx), [studentFact])
                .HandleAsync(new GrantRewardCommand(tenant, someClient, reward.Id, "badge:2"), CancellationToken.None);
        });
        Assert.Equal("gamification.reward_not_available", ex.Message);
    }

    [Fact]
    public async Task Migration_BackfillsEveryExistingRow_AsAClientsAndAStudios()
    {
        await using (var ctx = NewContext())
            await ctx.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        var tenant = Guid.NewGuid();
        var client = Guid.NewGuid();
        var rewardId = Guid.NewGuid();
        await using (var ctx = NewContext())
        {
            await ctx.Database.ExecuteSqlRawAsync(
                "INSERT INTO gamification.achievements (id, tenant_id, client_id, type, is_unlocked, unlocked_at, trigger_ref) "
                + "VALUES ({0}, {1}, {2}, 1, true, now(), 'legacy')", Guid.NewGuid(), tenant, client);
            await ctx.Database.ExecuteSqlRawAsync(
                "INSERT INTO gamification.point_transactions (id, tenant_id, client_id, delta, source, reason, occurred_at) "
                + "VALUES ({0}, {1}, {2}, 30, 'legacy:1', '', now())", Guid.NewGuid(), tenant, client);
            await ctx.Database.ExecuteSqlRawAsync(
                "INSERT INTO gamification.rewards (id, tenant_id, name, point_cost, is_active) "
                + "VALUES ({0}, {1}, 'Free class', 20, true)", rewardId, tenant);
            await ctx.Database.ExecuteSqlRawAsync(
                "INSERT INTO gamification.reward_grants (id, tenant_id, client_id, reward_id, points_spent, source, granted_at) "
                + "VALUES ({0}, {1}, {2}, {3}, 20, 'legacy:grant', now())", Guid.NewGuid(), tenant, client, rewardId);
        }

        await MigrateAsync();

        var studio = new TenantId(tenant);
        var subject = GamificationSubject.OfClient(client);
        await using var read = NewContext();
        var achievement = await new AchievementRepository(read).FindAsync(studio, subject, AchievementType.FirstBooking, CancellationToken.None);
        Assert.NotNull(achievement);
        Assert.Equal(subject, achievement.Subject);
        Assert.Equal(30, await new PointTransactionRepository(read).GetBalanceAsync(studio, subject, CancellationToken.None));
        Assert.True(await new RewardGrantRepository(read).ExistsBySourceAsync(studio, subject, "legacy:grant", CancellationToken.None));
        var reward = await new RewardRepository(read).FindAsync(studio, new RewardId(rewardId), CancellationToken.None);
        Assert.NotNull(reward);
        Assert.Equal(RewardOwner.Studio(studio), reward.Owner);
        Assert.Equal(studio, reward.TenantId);
    }

    [Fact]
    public async Task Migration_LeavesNoBackfillDefault_OnTheKindColumns()
    {
        await MigrateAsync();

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        foreach (var (table, column) in new[]
                 {
                     ("achievements", "subject_kind"), ("point_transactions", "subject_kind"),
                     ("reward_grants", "subject_kind"), ("rewards", "owner_kind"),
                 })
        {
            await using var command = new NpgsqlCommand(
                "SELECT column_default FROM information_schema.columns "
                + "WHERE table_schema = 'gamification' AND table_name = @t AND column_name = @c", connection);
            command.Parameters.AddWithValue("t", table);
            command.Parameters.AddWithValue("c", column);
            var result = await command.ExecuteScalarAsync();
            Assert.True(result is null or DBNull, $"{table}.{column} still has a default: {result}");
        }
    }
}
