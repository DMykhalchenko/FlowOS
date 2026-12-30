using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Gamification.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Gamification.Domain;

// #7397 — the owner's rules against the real database. A studio's tenant Guid and a teacher's actor Guid are the SAME value in
// the cases below (ADR-0019): only Postgres shows a predicate that forgot the kind, a CHECK that does not hold, a unique key that
// treats two NULL tenants as different, or a LIKE that reaches into another subject's grants.
[Trait("Category", "RequiresContainer")]
[Collection(GamificationPostgresCollection.Name)]
public sealed class RewardRulesOnPostgresTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string PreviousMigration = "20261019132528_GamificationSubjectAndRewardOwner";
    private static readonly BadgeSpec Lotus = BadgeSpec.Create("Lotus", "achievement", "first plan");
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"gamification_rules_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private GamificationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<GamificationDbContext>().UseNpgsql(_connectionString).Options);

    private async Task MigrateAsync()
    {
        await using var ctx = NewContext();
        await ctx.Database.MigrateAsync();
    }

    // Each call gets its own context, the way a command or an outbox message is handled in its own scope.
    private async Task<RewardRuleId> CreateAsync(RewardOwner owner, RewardKind kind, int value, BadgeSpec? badge = null)
    {
        await using var ctx = NewContext();
        return await new CreateRewardRuleHandler(new RewardRuleRepository(ctx)).HandleAsync(
            new CreateRewardRuleCommand(owner, RewardTrigger.PlanCompleted, 1, kind, value, badge), CancellationToken.None);
    }

    private async Task AwardAsync(RewardOwner owner, GamificationSubject subject, Guid enrollment)
    {
        await using var ctx = NewContext();
        await new AwardForLearningPlanHandler(
                new OwnerRewardRuleSource(new RewardRuleRepository(ctx), new DefaultRewardRuleSource()),
                new RuleRewardGiver(new AwardPointsHandler(new PointTransactionRepository(ctx)), new GrantRuleBadgeHandler(new RewardGrantRepository(ctx)), new GrantRuleFreeClassHandler(new RewardGrantRepository(ctx)), new GrantRuleDiscountHandler(new RewardGrantRepository(ctx))))
            .HandleAsync(
                new AwardForLearningPlanCommand(owner.TenantId, owner, subject, RewardTrigger.PlanCompleted, LearningPlanSources.PlanCompleted(enrollment), "r"),
                CancellationToken.None);
    }

    private async Task WithdrawAsync(TenantId? tenant, GamificationSubject subject, Guid enrollment)
    {
        await using var ctx = NewContext();
        await new ReverseLearningPlanAwardsHandler(new PointTransactionRepository(ctx))
            .HandleAsync(new ReverseLearningPlanAwardsCommand(tenant, subject, enrollment), CancellationToken.None);
    }

    // «Видано за жовтень · N»: the rewards the owner's own rules gave in a window — points by their ledger source, a badge by its grant —
    // for that owner only (a studio's tenant Guid equals a teacher's actor Guid here), and a withdrawal's reversal is not an award.
    [Fact]
    public async Task CountIssued_CountsOnlyTheOwnersRewardsInTheWindow_AndNotAReversal()
    {
        await MigrateAsync();
        var shared = Guid.NewGuid();
        var studio = RewardOwner.Studio(new TenantId(shared));
        var sameGuidTeacher = RewardOwner.Practitioner(PlatformActorId.From(shared));
        var client = GamificationSubject.OfClient(Guid.NewGuid());
        await CreateAsync(studio, RewardKind.Points, 50);
        await CreateAsync(studio, RewardKind.Badge, 0, Lotus);
        var enrollment = Guid.NewGuid();
        await AwardAsync(studio, client, enrollment);

        await using (var ctx = NewContext())
        {
            var repository = new RewardRuleRepository(ctx);
            var around = (new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero));

            Assert.Equal(2, await repository.CountIssuedAsync(studio, around.Item1, around.Item2, CancellationToken.None));
            Assert.Equal(0, await repository.CountIssuedAsync(sameGuidTeacher, around.Item1, around.Item2, CancellationToken.None));
            Assert.Equal(0, await repository.CountIssuedAsync(studio, new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2001, 1, 1, 0, 0, 0, TimeSpan.Zero), CancellationToken.None));
        }

        await WithdrawAsync(studio.TenantId, client, enrollment);

        await using var after = NewContext();
        Assert.Equal(2, await new RewardRuleRepository(after).CountIssuedAsync(studio, new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero), CancellationToken.None));
    }

    [Fact]
    public async Task Migration_KeepsAGrantThatExisted_AsTheRedemptionOfAPricedReward()
    {
        await using (var ctx = NewContext())
            await ctx.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        var tenant = Guid.NewGuid();
        var client = Guid.NewGuid();
        var rewardId = Guid.NewGuid();
        await using (var ctx = NewContext())
        {
            await ctx.Database.ExecuteSqlAsync(
                $"INSERT INTO gamification.rewards (id, tenant_id, owner_kind, owner_id, name, point_cost, is_active) VALUES ({rewardId}, {tenant}, 'Studio', {tenant}, 'Free class', 20, true)");
            await ctx.Database.ExecuteSqlAsync(
                $"INSERT INTO gamification.reward_grants (id, tenant_id, subject_kind, subject_id, reward_id, points_spent, source, granted_at) VALUES ({Guid.NewGuid()}, {tenant}, 'Client', {client}, {rewardId}, 20, 'legacy:grant', now())");
        }

        await MigrateAsync();

        await using var read = NewContext();
        var grant = await read.RewardGrants.SingleAsync();
        Assert.Equal(new RewardId(rewardId), grant.RewardId);
        Assert.Null(grant.RuleId);
        Assert.Equal(20, grant.PointsSpent);
    }

    [Fact]
    public async Task CheckConstraint_AGrantIsARedemptionOrARulesOutcome_NeverBothAndNeverNeither()
    {
        await MigrateAsync();
        await using var ctx = NewContext();
        var tenant = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var reward = Guid.NewGuid();
        var rule = Guid.NewGuid();

        var both = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlAsync(
            $"INSERT INTO gamification.reward_grants (id, tenant_id, subject_kind, subject_id, reward_id, rule_id, points_spent, source, granted_at) VALUES ({Guid.NewGuid()}, {tenant}, 'Client', {subject}, {reward}, {rule}, 0, 'a', now())"));
        var neither = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlAsync(
            $"INSERT INTO gamification.reward_grants (id, tenant_id, subject_kind, subject_id, points_spent, source, granted_at) VALUES ({Guid.NewGuid()}, {tenant}, 'Client', {subject}, 0, 'b', now())"));

        Assert.Equal(PostgresErrorCodes.CheckViolation, both.SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, neither.SqlState);
    }

    [Fact]
    public async Task CheckConstraint_HoldsTheRuleOwnerRule()
    {
        await MigrateAsync();
        await using var ctx = NewContext();
        var owner = Guid.NewGuid();

        var studioWithAnotherTenant = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlAsync(
            $"INSERT INTO gamification.reward_rules (id, tenant_id, owner_kind, owner_id, trigger, threshold, kind, value, is_active, created_at, updated_at) VALUES ({Guid.NewGuid()}, {Guid.NewGuid()}, 'Studio', {owner}, 'PlanCompleted', 1, 'Points', 5, true, now(), now())"));
        var teacherWithATenant = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlAsync(
            $"INSERT INTO gamification.reward_rules (id, tenant_id, owner_kind, owner_id, trigger, threshold, kind, value, is_active, created_at, updated_at) VALUES ({Guid.NewGuid()}, {owner}, 'Practitioner', {owner}, 'PlanCompleted', 1, 'Points', 5, true, now(), now())"));

        Assert.Equal(PostgresErrorCodes.CheckViolation, studioWithAnotherTenant.SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, teacherWithATenant.SqlState);
    }

    [Fact]
    public async Task OneGuid_AsAStudioAndAsATeacher_AreTwoOwners_ThatNoRuleReadConfuses()
    {
        await MigrateAsync();
        var shared = Guid.NewGuid();
        var studio = new RewardOwner(RewardOwnerKind.Studio, shared);
        var teacher = new RewardOwner(RewardOwnerKind.Practitioner, shared);
        var studiosRule = await CreateAsync(studio, RewardKind.Points, 11);
        var teachersRule = await CreateAsync(teacher, RewardKind.Badge, 0, Lotus);

        await using var ctx = NewContext();
        var rules = new RewardRuleRepository(ctx);

        Assert.Equal(studiosRule, (await rules.FindAsync(studio, studiosRule, CancellationToken.None))!.Id);
        Assert.Null(await rules.FindAsync(teacher, studiosRule, CancellationToken.None));
        Assert.Null(await rules.FindAsync(studio, teachersRule, CancellationToken.None));
        Assert.Equal(teachersRule, Assert.Single(await rules.GetByOwnerAsync(teacher, true, CancellationToken.None)).Id);
        Assert.Equal(studiosRule, Assert.Single(await rules.GetForTriggerAsync(studio, RewardTrigger.PlanCompleted, CancellationToken.None)).Id);
        Assert.Equal(teachersRule, Assert.Single(await rules.GetOwnedByActorAsync(PlatformActorId.From(shared), CancellationToken.None)).Id);
    }

    [Fact]
    public async Task TheCapCounts_ActiveRulesOfOneOwner_ByKindAndId_NotAnotherOwnerSharingTheGuid()
    {
        await MigrateAsync();
        var shared = Guid.NewGuid();
        var studio = new RewardOwner(RewardOwnerKind.Studio, shared);
        var teacher = new RewardOwner(RewardOwnerKind.Practitioner, shared);
        for (var i = 0; i < RewardRule.MaxActivePerOwner; i++)
            await CreateAsync(studio, RewardKind.Points, 10 + i);
        var teachersRule = await CreateAsync(teacher, RewardKind.Points, 5);

        await using (var ctx = NewContext())
        {
            var rules = new RewardRuleRepository(ctx);
            Assert.Equal(20, await rules.CountActiveAsync(studio, CancellationToken.None));
            Assert.Equal(1, await rules.CountActiveAsync(teacher, CancellationToken.None));
        }

        // Refused at the 21st through the real handler and database; a deactivated rule frees a place.
        await using (var ctx = NewContext())
        {
            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => new CreateRewardRuleHandler(new RewardRuleRepository(ctx))
                .HandleAsync(new CreateRewardRuleCommand(studio, RewardTrigger.PlanCompleted, 1, RewardKind.Points, 5, null), CancellationToken.None));
            Assert.Equal("gamification.rule_limit_reached", thrown.Message);
        }

        await using (var ctx = NewContext())
        {
            var first = await ctx.RewardRules.FirstAsync(r => r.OwnerKind == RewardOwnerKind.Studio && r.OwnerId == shared);
            await new DeactivateRewardRuleHandler(new RewardRuleRepository(ctx))
                .HandleAsync(new DeactivateRewardRuleCommand(studio, first.Id), CancellationToken.None);
        }

        await CreateAsync(studio, RewardKind.Points, 99);
        await using var read = NewContext();
        Assert.Equal(20, await new RewardRuleRepository(read).CountActiveAsync(studio, CancellationToken.None));
        Assert.NotNull(await new RewardRuleRepository(read).FindAsync(teacher, teachersRule, CancellationToken.None));
    }

    [Fact]
    public async Task ARule_RoundTrips_WithItsBadge_AndItsTriggerAndKindStoredAsText()
    {
        await MigrateAsync();
        var teacher = RewardOwner.Practitioner(PlatformActorId.New());
        var id = await CreateAsync(teacher, RewardKind.Badge, 0, Lotus);

        await using var ctx = NewContext();
        var rule = await new RewardRuleRepository(ctx).FindAsync(teacher, id, CancellationToken.None);

        Assert.NotNull(rule);
        Assert.Null(rule.TenantId);
        Assert.Equal(Lotus, rule.Badge);
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT trigger, kind FROM gamification.reward_rules", connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("PlanCompleted", reader.GetString(0));
        Assert.Equal("Badge", reader.GetString(1));
    }

    [Fact]
    public async Task APlanCompleted_GivesAStudiosClientAndATeachersStudent_WhatTheOwnersRulesSay_Once()
    {
        await MigrateAsync();
        var tenant = TenantId.New();
        var studio = RewardOwner.Studio(tenant);
        var teacher = RewardOwner.Practitioner(PlatformActorId.New());
        var client = GamificationSubject.OfClient(Guid.NewGuid());
        var student = GamificationSubject.OfActor(PlatformActorId.New());
        await CreateAsync(studio, RewardKind.Points, 80);
        await CreateAsync(studio, RewardKind.Badge, 0, Lotus);
        await CreateAsync(teacher, RewardKind.Badge, 0, Lotus);
        var studiosEnrollment = Guid.NewGuid();
        var teachersEnrollment = Guid.NewGuid();

        // Delivered twice, the way an outbox may: the unique key — NULLS NOT DISTINCT for a teacher's tenant-less student — holds it to one.
        for (var i = 0; i < 2; i++)
        {
            await AwardAsync(studio, client, studiosEnrollment);
            await AwardAsync(teacher, student, teachersEnrollment);
        }

        await using var ctx = NewContext();
        var points = await ctx.PointTransactions.ToListAsync();
        var grants = await ctx.RewardGrants.ToListAsync();
        Assert.Equal(80, Assert.Single(points).Delta);
        Assert.Equal(client, points[0].Subject);
        Assert.Equal(2, grants.Count);
        Assert.Equal(tenant, grants.Single(g => g.Subject == client).TenantId);
        Assert.Null(grants.Single(g => g.Subject == student).TenantId);
    }

    [Fact]
    public async Task ACompletedPlan_KeepsItsBadge_AndWithdrawalReadsOnlyThatSubjectsPoints()
    {
        await MigrateAsync();
        var tenant = TenantId.New();
        var studio = RewardOwner.Studio(tenant);
        var shared = Guid.NewGuid();
        var client = GamificationSubject.OfClient(shared);
        // Same Guid, other kind: a platform actor who is NOT the client, with an enrollment of the very same id.
        var actor = GamificationSubject.OfActor(PlatformActorId.From(shared));
        var teacher = RewardOwner.Practitioner(PlatformActorId.New());
        await CreateAsync(studio, RewardKind.Badge, 0, Lotus);
        await CreateAsync(teacher, RewardKind.Badge, 0, Lotus);
        var enrollment = Guid.NewGuid();
        await AwardAsync(studio, client, enrollment);
        await AwardAsync(teacher, actor, enrollment);

        await WithdrawAsync(tenant, client, enrollment);
        await WithdrawAsync(tenant, client, enrollment);

        await using var ctx = NewContext();
        var grants = await ctx.RewardGrants.ToListAsync();
        Assert.Equal(2, grants.Count);
        Assert.All(grants, g => Assert.NotNull(g.BadgeName));
        Assert.Empty(await ctx.PointTransactions.ToListAsync());
    }

    [Fact]
    public async Task Merge_MovesATeachersRules_ButNotAStudiosThatSharesTheRetiredGuid()
    {
        await MigrateAsync();
        var retired = PlatformActorId.New();
        var survivor = PlatformActorId.New();
        var studioWithTheGuid = new RewardOwner(RewardOwnerKind.Studio, retired.Value);
        var teachersRule = await CreateAsync(RewardOwner.Practitioner(retired), RewardKind.Points, 5);
        var studiosRule = await CreateAsync(studioWithTheGuid, RewardKind.Points, 6);

        await using (var ctx = NewContext())
        {
            await new MoveGamificationOnMergeHandler(
                    new AchievementRepository(ctx), new PointTransactionRepository(ctx), new RewardGrantRepository(ctx),
                    new RewardRepository(ctx), new RewardRuleRepository(ctx), new AttendedVisitRepository(ctx))
                .HandleAsync(new MoveGamificationOnMergeCommand(survivor.Value, retired.Value), CancellationToken.None);
        }

        await using var read = NewContext();
        var rules = new RewardRuleRepository(read);
        Assert.NotNull(await rules.FindAsync(RewardOwner.Practitioner(survivor), teachersRule, CancellationToken.None));
        Assert.Null(await rules.FindAsync(RewardOwner.Practitioner(retired), teachersRule, CancellationToken.None));
        Assert.NotNull(await rules.FindAsync(studioWithTheGuid, studiosRule, CancellationToken.None));
    }

    [Fact]
    public async Task Probe_CountsATeachersRule_AsTheirData_ButNotAStudiosThatSharesTheGuid()
    {
        await MigrateAsync();
        var teacher = PlatformActorId.New();
        var neighbour = PlatformActorId.New();
        await CreateAsync(RewardOwner.Practitioner(teacher), RewardKind.Points, 5);
        await CreateAsync(new RewardOwner(RewardOwnerKind.Studio, neighbour.Value), RewardKind.Points, 5);

        await using var ctx = NewContext();
        var probe = new GamificationActorEmptinessProbe(ctx);

        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(teacher, CancellationToken.None));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(neighbour, CancellationToken.None));
    }
}
