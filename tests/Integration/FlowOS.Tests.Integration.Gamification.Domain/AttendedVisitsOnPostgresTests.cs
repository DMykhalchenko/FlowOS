using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Gamification.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Gamification.Domain;

// #7398 — the attended-visit ledger against the real database: the unique key with NULLS NOT DISTINCT (a teacher's visits have no tenant),
// the CHECKs pairing tenant, owner and subject, an owner predicate that matches Kind AND Id (a teacher's actor Guid equals a studio's tenant
// Guid below, ADR-0019), the «N attendances» rule end to end, the account merge and the emptiness probe.
[Trait("Category", "RequiresContainer")]
[Collection(GamificationPostgresCollection.Name)]
public sealed class AttendedVisitsOnPostgresTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset RuleMade = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"gamification_visits_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = NewContext();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private GamificationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<GamificationDbContext>().UseNpgsql(_connectionString).Options);

    // Each call gets its own context, the way one outbox message is handled in its own scope.
    private async Task ReconcileAsync(RewardOwner owner, Guid occurrence, DateTimeOffset heldAt, params GamificationSubject[] present)
    {
        await using var ctx = NewContext();
        await new ReconcileAttendedVisitsHandler(
                new AttendedVisitRepository(ctx),
                new OwnerRewardRuleSource(new RewardRuleRepository(ctx), new DefaultRewardRuleSource()),
                new RuleRewardGiver(new AwardPointsHandler(new PointTransactionRepository(ctx)), new GrantRuleBadgeHandler(new RewardGrantRepository(ctx)), new GrantRuleFreeClassHandler(new RewardGrantRepository(ctx)), new GrantRuleDiscountHandler(new RewardGrantRepository(ctx))),
                new UnlockAchievementHandler(new AchievementRepository(ctx)),
                TimeProvider.System,
                new KyivWeeks())
            .HandleAsync(new ReconcileAttendedVisitsCommand(owner, occurrence, heldAt, present), CancellationToken.None);
    }

    private async Task SaveAsync(params object[] rows)
    {
        await using var ctx = NewContext();
        foreach (var row in rows)
            ctx.Add(row);
        await ctx.SaveChangesAsync();
    }

    [Fact]
    public async Task ATeachersClassReconciledTwice_HoldsOneVisit_AndASecondRowIsRefusedByTheKey()
    {
        var teacher = RewardOwner.Practitioner(PlatformActorId.New());
        var student = GamificationSubject.OfActor(PlatformActorId.New());
        var occurrence = Guid.NewGuid();

        await ReconcileAsync(teacher, occurrence, RuleMade, student);
        await ReconcileAsync(teacher, occurrence, RuleMade, student);

        await using (var ctx = NewContext())
            Assert.Single(await ctx.AttendedVisits.Where(v => v.OccurrenceId == occurrence).ToListAsync());

        // Two NULL tenants must collide: without NULLS NOT DISTINCT a teacher's student could hold the same class twice.
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() =>
            SaveAsync(AttendedVisit.Record(teacher, student, occurrence, RuleMade, RuleMade)));
        Assert.Equal("uq_attended_visits_tenant_subject_source", Assert.IsType<PostgresException>(duplicate.InnerException).ConstraintName);
    }

    [Fact]
    public async Task AClassThatChangedHands_MovesItsVisit_WithoutASecondRowUnderTheSameKey()
    {
        var first = RewardOwner.Practitioner(PlatformActorId.New());
        var second = RewardOwner.Practitioner(PlatformActorId.New());
        var student = GamificationSubject.OfActor(PlatformActorId.New());
        var occurrence = Guid.NewGuid();

        await ReconcileAsync(first, occurrence, RuleMade, student);
        await ReconcileAsync(second, occurrence, RuleMade, student);

        await using var ctx = NewContext();
        Assert.Equal(second, Assert.Single(await ctx.AttendedVisits.Where(v => v.OccurrenceId == occurrence).ToListAsync()).Owner);
    }

    [Fact]
    public async Task ARowWhoseTenantDisagreesWithItsOwner_IsRefusedByTheCheck()
    {
        var studio = RewardOwner.Studio(TenantId.New());
        var visit = AttendedVisit.Record(studio, GamificationSubject.OfClient(Guid.NewGuid()), Guid.NewGuid(), RuleMade, RuleMade);
        await SaveAsync(visit);

        await using var ctx = NewContext();
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.ExecuteSqlRawAsync(
            "UPDATE gamification.attended_visits SET tenant_id = {0} WHERE id = {1}", Guid.NewGuid(), visit.Id.Value));
        Assert.Equal("ck_attended_visits_tenant_matches_owner", refused.ConstraintName);
    }

    [Fact]
    public async Task ATeachersRuleOfTwo_FiresOnce_AndNeverCountsTheStudioThatSharesTheTeachersGuid()
    {
        var actor = PlatformActorId.New();
        var teacher = RewardOwner.Practitioner(actor);
        var studioWithTheSameGuid = RewardOwner.Studio(new TenantId(actor.Value));
        var student = GamificationSubject.OfActor(PlatformActorId.New());
        var client = GamificationSubject.OfClient(student.Id);
        await SaveAsync(RewardRule.Create(teacher, RewardTrigger.Attendances, 2, RewardKind.Points, 30, null, RuleMade));

        await ReconcileAsync(studioWithTheSameGuid, Guid.NewGuid(), RuleMade.AddDays(1), client);
        await ReconcileAsync(teacher, Guid.NewGuid(), RuleMade.AddDays(-1), student);
        await ReconcileAsync(teacher, Guid.NewGuid(), RuleMade.AddDays(2), student);

        await using (var ctx = NewContext())
            Assert.Equal(0, await new PointTransactionRepository(ctx).GetBalanceAsync(null, student, CancellationToken.None));

        await ReconcileAsync(teacher, Guid.NewGuid(), RuleMade.AddDays(3), student);
        await ReconcileAsync(teacher, Guid.NewGuid(), RuleMade.AddDays(4), student);

        await using (var ctx = NewContext())
        {
            Assert.Equal(30, await new PointTransactionRepository(ctx).GetBalanceAsync(null, student, CancellationToken.None));
            Assert.Equal(0, await new PointTransactionRepository(ctx).GetBalanceAsync(studioWithTheSameGuid.TenantId, client, CancellationToken.None));
            Assert.NotNull(await new AchievementRepository(ctx).FindAsync(null, student, AchievementType.FirstAttendance, CancellationToken.None));
        }
    }

    [Fact]
    public async Task AMerge_MovesTheVisitsAPersonMadeAndTheVisitsToTheirOwnClasses_AndTheProbeSeesThem()
    {
        var retired = PlatformActorId.New();
        var survivor = PlatformActorId.New();
        var otherTeacher = RewardOwner.Practitioner(PlatformActorId.New());
        var someStudent = GamificationSubject.OfActor(PlatformActorId.New());
        var made = AttendedVisit.Record(otherTeacher, GamificationSubject.OfActor(retired), Guid.NewGuid(), RuleMade, RuleMade);
        var toTheirClass = AttendedVisit.Record(RewardOwner.Practitioner(retired), someStudent, Guid.NewGuid(), RuleMade, RuleMade);
        await SaveAsync(made, toTheirClass);

        await using (var ctx = NewContext())
            Assert.Equal(ProbeAnswer.NonZero, await new GamificationActorEmptinessProbe(ctx).ProbeAsync(retired, CancellationToken.None));

        await using (var ctx = NewContext())
        {
            await new MoveGamificationOnMergeHandler(
                    new AchievementRepository(ctx), new PointTransactionRepository(ctx), new RewardGrantRepository(ctx),
                    new RewardRepository(ctx), new RewardRuleRepository(ctx), new AttendedVisitRepository(ctx))
                .HandleAsync(new MoveGamificationOnMergeCommand(survivor.Value, retired.Value), CancellationToken.None);
        }

        await using (var ctx = NewContext())
        {
            var visits = new AttendedVisitRepository(ctx);
            Assert.Equal(made.Id, Assert.Single(await visits.GetHeldByActorAsync(survivor, CancellationToken.None)).Id);
            Assert.Equal(toTheirClass.Id, Assert.Single(await visits.GetOwnedByActorAsync(survivor, CancellationToken.None)).Id);
            Assert.Equal(ProbeAnswer.Zero, await new GamificationActorEmptinessProbe(ctx).ProbeAsync(retired, CancellationToken.None));
        }
    }

    // #7335 — the «Навчання» read on the real database: a client of another person that shares the actor's Guid is not this person, and a
    // grant of points (not a badge) is not a badge.
    [Fact]
    public async Task TheOverview_ReadsOnlyThePersonsOwnBadgeGrantsAndVisits_ByKindAndId()
    {
        var actor = PlatformActorId.New();
        var me = GamificationSubject.OfActor(actor);
        var notMe = GamificationSubject.OfClient(actor.Value);
        var teacher = RewardOwner.Practitioner(PlatformActorId.New());
        var studio = RewardOwner.Studio(TenantId.New());
        var badge = RewardRule.Create(teacher, RewardTrigger.Attendances, 1, RewardKind.Badge, 0, BadgeSpec.Create("Перше", "attendance", null), RuleMade);
        var other = RewardRule.Create(teacher, RewardTrigger.Attendances, 9, RewardKind.Badge, 0, BadgeSpec.Create("Дев'ять", "crown", null), RuleMade);
        var now = new DateTimeOffset(2026, 11, 13, 10, 0, 0, TimeSpan.Zero);
        await SaveAsync(
            badge, other,
            RewardGrant.GrantBadgeFromRule(null, me, badge.Id, badge.Badge!.Value, $"attendances@{badge.Id.Value}", now),
            PointTransaction.Award(null, me, 10, "x", "r", now),
            AttendedVisit.Record(teacher, me, Guid.NewGuid(), now.AddDays(-7), now),
            AttendedVisit.Record(studio, notMe, Guid.NewGuid(), now, now));

        await using var ctx = NewContext();
        var overview = await new GetAchievementsOverviewQueryHandler(
                new AttendedVisitRepository(ctx), new RewardGrantRepository(ctx), new RewardRuleRepository(ctx), new KyivWeeks(), new FixedTime(now))
            .HandleAsync(new GetAchievementsOverviewQuery(actor, [], []), CancellationToken.None);

        Assert.True(overview.HasVisits);
        Assert.Equal(1, overview.LastWeeks.Sum());
        Assert.Equal(
            new[] { (badge.Id.Value, true), (other.Id.Value, false) },
            overview.Badges.Select(b => (b.RuleId, b.Earned)));
    }

    // #10291 (DEC-404) — the replay on the real database: visits only, a re-run adds nothing, and no points or achievement row appears.
    [Fact]
    public async Task TheHistoryReplay_RecordsVisitsOnly_AndARerunAddsNothing()
    {
        var teacher = RewardOwner.Practitioner(PlatformActorId.New());
        var student = GamificationSubject.OfActor(PlatformActorId.New());
        var occurrence = Guid.NewGuid();
        await SaveAsync(RewardRule.Create(teacher, RewardTrigger.Attendances, 1, RewardKind.Points, 10, null, RuleMade.AddDays(-90)));

        async Task<int> Replay()
        {
            await using var ctx = NewContext();
            return await new RecordAttendedVisitHistoryHandler(new AttendedVisitRepository(ctx), new FixedTime(RuleMade))
                .HandleAsync(new RecordAttendedVisitHistoryCommand(teacher, occurrence, RuleMade.AddDays(-30), [student]), CancellationToken.None);
        }

        Assert.Equal(1, await Replay());
        Assert.Equal(0, await Replay());

        await using var read = NewContext();
        Assert.Single(await read.AttendedVisits.Where(v => v.OccurrenceId == occurrence).ToListAsync());
        Assert.Contains(occurrence, await new AttendedVisitRepository(read).GetRecordedOccurrenceIdsAsync(CancellationToken.None));
        Assert.Equal(0, await read.PointTransactions.CountAsync(t => t.SubjectId == student.Id));
        Assert.Equal(0, await read.Achievements.CountAsync(a => a.SubjectId == student.Id));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class KyivWeeks : IStreakTimeZone
    {
        public TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    }
}
