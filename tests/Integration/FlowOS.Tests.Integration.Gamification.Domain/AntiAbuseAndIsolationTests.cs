using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Gamification.Domain;

// #6575 (Gamification S6, DEC-154) — anti-abuse and isolation against a real database. The cases S1, S2 and #7397 already pin (the
// subject/tenant CHECKs, one Guid as a client and as an actor on achievements and points, the NULLS NOT DISTINCT keys on those two,
// the withdrawal reading only its own enrollment and subject, the owner-kind reads of rewards and rules) are not repeated here; this
// file closes what the audit of them left open: the reward-grant key, a client Guid shared by two studios, and a redelivered redemption.
[Trait("Category", "RequiresContainer")]
[Collection(GamificationPostgresCollection.Name)]
public sealed class AntiAbuseAndIsolationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"gamification_abuse_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = NewContext();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private GamificationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<GamificationDbContext>().UseNpgsql(_connectionString).Options);

    private async Task SaveAsync(params object[] aggregates)
    {
        await using var ctx = NewContext();
        foreach (var aggregate in aggregates)
            ctx.Add(aggregate);
        await ctx.SaveChangesAsync();
    }

    private async Task AwardAsync(TenantId? tenant, GamificationSubject subject, int points, string source)
    {
        await using var ctx = NewContext();
        await new AwardPointsHandler(new PointTransactionRepository(ctx))
            .HandleAsync(new AwardPointsCommand(tenant, subject, points, source, "r"), CancellationToken.None);
    }

    private async Task RedeemAsync(
        TenantId? tenant, GamificationSubject subject, RewardId reward, string source, params IPractitionerStudentFact[] studentFacts)
    {
        await using var ctx = NewContext();
        await new GrantRewardHandler(new RewardRepository(ctx), new RewardGrantRepository(ctx), new PointTransactionRepository(ctx), studentFacts)
            .HandleAsync(new GrantRewardCommand(tenant, subject, reward, source), CancellationToken.None);
    }

    private async Task<int> BalanceAsync(TenantId? tenant, GamificationSubject subject)
    {
        await using var ctx = NewContext();
        return await new PointTransactionRepository(ctx).GetBalanceAsync(tenant, subject, CancellationToken.None);
    }

    private static Achievement Unlocked(TenantId? tenant, GamificationSubject subject, AchievementType type)
    {
        var a = Achievement.Create(tenant, subject, type);
        a.Unlock("t:1", Now);
        return a;
    }

    [Fact]
    public async Task TheRewardGrantKey_TreatsTwoNullTenantsAsEqual_ForAnActor()
    {
        var actor = GamificationSubject.OfActor(PlatformActorId.New());
        var reward = Reward.Create(RewardOwner.Practitioner(PlatformActorId.New()), "Badge", 0);
        await SaveAsync(reward, RewardGrant.Grant(null, actor, reward.Id, 0, "once", Now));

        // A plain unique index would let a second (NULL, actor, source) row in: every teacher-plan row has tenant_id NULL (DEC-154 item 3).
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(RewardGrant.Grant(null, actor, reward.Id, 0, "once", Now)));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(ex.InnerException).SqlState);
    }

    [Fact]
    public async Task OneGrantSource_IsPerSubject_AClientAndAnActorWithOneGuidDoNotCollide()
    {
        var shared = Guid.NewGuid();
        var tenant = TenantId.New();
        var asClient = GamificationSubject.OfClient(shared);
        var asActor = GamificationSubject.OfActor(PlatformActorId.From(shared));
        var studios = Reward.Create(RewardOwner.Studio(tenant), "Free class", 0);
        var teachers = Reward.Create(RewardOwner.Practitioner(PlatformActorId.New()), "Badge", 0);

        await SaveAsync(studios, teachers,
            RewardGrant.Grant(tenant, asClient, studios.Id, 0, "same-source", Now),
            RewardGrant.Grant(null, asActor, teachers.Id, 0, "same-source", Now));

        await using var read = NewContext();
        var grants = new RewardGrantRepository(read);
        Assert.True(await grants.ExistsBySourceAsync(tenant, asClient, "same-source", CancellationToken.None));
        Assert.True(await grants.ExistsBySourceAsync(null, asActor, "same-source", CancellationToken.None));
        // …and neither answers for the other: the client is not found under the actor's (null) scope, nor the actor under the tenant's.
        Assert.False(await grants.ExistsBySourceAsync(null, asClient, "same-source", CancellationToken.None));
        Assert.False(await grants.ExistsBySourceAsync(tenant, asActor, "same-source", CancellationToken.None));
    }

    [Fact]
    public async Task OneClientGuidInTwoStudios_IsTwoSubjects_NothingCrossesTheTenant()
    {
        var client = Guid.NewGuid();
        var studioA = TenantId.New();
        var studioB = TenantId.New();
        var subject = GamificationSubject.OfClient(client);
        var rewardA = Reward.Create(RewardOwner.Studio(studioA), "A", 10);
        await SaveAsync(rewardA, Unlocked(studioA, subject, AchievementType.FirstBooking));
        await AwardAsync(studioA, subject, 30, "step:1");
        await RedeemAsync(studioA, subject, rewardA.Id, "r:1");

        await using var read = NewContext();
        Assert.Equal(20, await new PointTransactionRepository(read).GetBalanceAsync(studioA, subject, CancellationToken.None));
        Assert.Equal(0, await new PointTransactionRepository(read).GetBalanceAsync(studioB, subject, CancellationToken.None));
        Assert.True(await new RewardGrantRepository(read).ExistsBySourceAsync(studioA, subject, "r:1", CancellationToken.None));
        Assert.False(await new RewardGrantRepository(read).ExistsBySourceAsync(studioB, subject, "r:1", CancellationToken.None));
        Assert.NotNull(await new AchievementRepository(read).FindAsync(studioA, subject, AchievementType.FirstBooking, CancellationToken.None));
        Assert.Null(await new AchievementRepository(read).FindAsync(studioB, subject, AchievementType.FirstBooking, CancellationToken.None));
    }

    [Fact]
    public async Task ARedeliveredRedemption_GrantsAndSpendsOnce()
    {
        var tenant = TenantId.New();
        var client = GamificationSubject.OfClient(Guid.NewGuid());
        var reward = Reward.Create(RewardOwner.Studio(tenant), "Free class", 10);
        await SaveAsync(reward);
        await AwardAsync(tenant, client, 30, "seed:1");

        await RedeemAsync(tenant, client, reward.Id, "r:once");
        await RedeemAsync(tenant, client, reward.Id, "r:once");

        await using var read = NewContext();
        Assert.Equal(1, await read.RewardGrants.CountAsync());
        Assert.Equal(20, await new PointTransactionRepository(read).GetBalanceAsync(tenant, client, CancellationToken.None));
    }

    [Fact]
    public async Task AStudiosReward_CannotBeRedeemedFromAnotherStudio_AndNothingIsSpent()
    {
        var studioA = TenantId.New();
        var studioB = TenantId.New();
        var client = GamificationSubject.OfClient(Guid.NewGuid());
        var rewardOfB = Reward.Create(RewardOwner.Studio(studioB), "B's class", 10);
        await SaveAsync(rewardOfB);
        await AwardAsync(studioA, client, 30, "seed:1");

        // «Not available», not «forbidden»: another studio's reward does not leak its existence.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RedeemAsync(studioA, client, rewardOfB.Id, "r:1"));

        Assert.Equal("gamification.reward_not_available", ex.Message);
        Assert.Equal(30, await BalanceAsync(studioA, client));
        await using var read = NewContext();
        Assert.Equal(0, await read.RewardGrants.CountAsync());
    }

    [Fact]
    public async Task ATeachersReward_IsRefusedToAnActorWhoIsNotTheirStudent_AndNothingIsSpent()
    {
        // #10290 — turned around from the pinned limit «…TodayNoRelationshipIsChecked». A platform actor has one ledger across every
        // teacher (DEC-154), so the tenant scope cannot tell two teachers apart: the handler asks whether the actor is the owner's
        // student. Points earned on teacher A's plan do not buy teacher B's reward.
        var teacherA = PlatformActorId.New();
        var teacherB = PlatformActorId.New();
        var studentActor = PlatformActorId.New();
        var student = GamificationSubject.OfActor(studentActor);
        var rewardOfB = Reward.Create(RewardOwner.Practitioner(teacherB), "B's badge", 10);
        await SaveAsync(rewardOfB);
        await AwardAsync(null, student, 30, $"completed:{teacherA.Value}"); // earned on teacher A's plan

        // «Not available», not «forbidden», for the reason another studio's reward is: it does not leak.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RedeemAsync(null, student, rewardOfB.Id, "r:1", new FixedStudentFact((teacherA, studentActor))));

        Assert.Equal("gamification.reward_not_available", ex.Message);
        Assert.Equal(30, await BalanceAsync(null, student));
        await using var read = NewContext();
        Assert.Equal(0, await read.RewardGrants.CountAsync());
    }

    [Fact]
    public async Task ATeachersReward_IsRefused_WhenNoStudentFactIsRegistered()
    {
        // Fails closed: no module answering means nobody is anyone's student.
        var teacher = PlatformActorId.New();
        var student = GamificationSubject.OfActor(PlatformActorId.New());
        var reward = Reward.Create(RewardOwner.Practitioner(teacher), "Badge", 0);
        await SaveAsync(reward);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RedeemAsync(null, student, reward.Id, "r:1"));

        Assert.Equal("gamification.reward_not_available", ex.Message);
        await using var read = NewContext();
        Assert.Equal(0, await read.RewardGrants.CountAsync());
    }

    [Fact]
    public async Task ATeachersReward_IsGranted_WhenAnyOneFactSaysTheActorIsTheirStudent()
    {
        var teacher = PlatformActorId.New();
        var studentActor = PlatformActorId.New();
        var student = GamificationSubject.OfActor(studentActor);
        var reward = Reward.Create(RewardOwner.Practitioner(teacher), "Badge", 10);
        await SaveAsync(reward);
        await AwardAsync(null, student, 30, $"completed:{teacher.Value}");

        // Two facts, as in the host (an enrollment; an attended class): one saying no does not veto the other saying yes.
        await RedeemAsync(null, student, reward.Id, "r:1", new FixedStudentFact(), new FixedStudentFact((teacher, studentActor)));

        await using var read = NewContext();
        Assert.Equal(1, await read.RewardGrants.CountAsync());
        Assert.Equal(20, await new PointTransactionRepository(read).GetBalanceAsync(null, student, CancellationToken.None));
    }

    [Fact]
    public async Task ARewardCannotBeRedeemedWithoutTheBalance_AndNothingIsWritten()
    {
        var tenant = TenantId.New();
        var client = GamificationSubject.OfClient(Guid.NewGuid());
        var reward = Reward.Create(RewardOwner.Studio(tenant), "Free class", 50);
        await SaveAsync(reward);
        await AwardAsync(tenant, client, 49, "seed:1");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RedeemAsync(tenant, client, reward.Id, "r:1"));

        Assert.Equal("gamification.insufficient_points", ex.Message);
        Assert.Equal(49, await BalanceAsync(tenant, client));
        await using var read = NewContext();
        Assert.Equal(0, await read.RewardGrants.CountAsync());
    }
}
