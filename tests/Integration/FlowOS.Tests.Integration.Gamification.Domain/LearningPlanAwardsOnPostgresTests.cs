using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Gamification.Domain;

// #6571 — what a learning plan's triggers earn and what a withdrawal gives back, against the real database. The reversal finds an
// enrollment's awards with a source PREFIX (a LIKE), and a studio's client and a teacher's student may share one Guid (ADR-0019), so
// the read has to match the tenant, the Kind AND the Id: only a real Postgres shows a predicate that forgot one.
[Trait("Category", "RequiresContainer")]
[Collection(GamificationPostgresCollection.Name)]
public sealed class LearningPlanAwardsOnPostgresTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"gamification_plans_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = NewContext();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private GamificationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<GamificationDbContext>().UseNpgsql(_connectionString).Options);

    // Every call gets its own context, the way an outbox message is handled in its own scope.
    private async Task AwardAsync(TenantId? tenant, RewardOwner owner, GamificationSubject subject, RewardTrigger trigger, string source)
    {
        await using var ctx = NewContext();
        await new AwardForLearningPlanHandler(
                new DefaultRewardRuleSource(), new RuleRewardGiver(new AwardPointsHandler(new PointTransactionRepository(ctx)), new GrantRuleBadgeHandler(new RewardGrantRepository(ctx)), new GrantRuleFreeClassHandler(new RewardGrantRepository(ctx)), new GrantRuleDiscountHandler(new RewardGrantRepository(ctx))))
            .HandleAsync(new AwardForLearningPlanCommand(tenant, owner, subject, trigger, source, "r"), CancellationToken.None);
    }

    private async Task ReverseAsync(TenantId? tenant, GamificationSubject subject, Guid enrollment)
    {
        await using var ctx = NewContext();
        await new ReverseLearningPlanAwardsHandler(new PointTransactionRepository(ctx))
            .HandleAsync(new ReverseLearningPlanAwardsCommand(tenant, subject, enrollment), CancellationToken.None);
    }

    private async Task<int> BalanceAsync(TenantId? tenant, GamificationSubject subject)
    {
        await using var ctx = NewContext();
        return await new PointTransactionRepository(ctx).GetBalanceAsync(tenant, subject, CancellationToken.None);
    }

    private async Task<int> EntriesAsync()
    {
        await using var ctx = NewContext();
        return await ctx.PointTransactions.CountAsync();
    }

    private async Task EarnAsync(TenantId? tenant, RewardOwner owner, GamificationSubject subject, Guid enrollment)
    {
        await AwardAsync(tenant, owner, subject, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(enrollment));
        await AwardAsync(tenant, owner, subject, RewardTrigger.StepCompleted, LearningPlanSources.Step(enrollment, Guid.NewGuid()));
        await AwardAsync(tenant, owner, subject, RewardTrigger.StepCompleted, LearningPlanSources.Step(enrollment, Guid.NewGuid()));
        await AwardAsync(tenant, owner, subject, RewardTrigger.PlanCompleted, LearningPlanSources.PlanCompleted(enrollment));
    }

    [Fact]
    public async Task AStudiosClient_EarnsAndGivesBack_AndATeachersStudent_DoesToo()
    {
        var tenant = TenantId.New();
        var client = GamificationSubject.OfClient(Guid.NewGuid());
        var student = GamificationSubject.OfActor(PlatformActorId.New());
        var studio = RewardOwner.Studio(tenant);
        var teacher = RewardOwner.Practitioner(PlatformActorId.New());
        var clientEnrollment = Guid.NewGuid();
        var studentEnrollment = Guid.NewGuid();
        await EarnAsync(tenant, studio, client, clientEnrollment);
        await EarnAsync(null, teacher, student, studentEnrollment);
        Assert.Equal(70, await BalanceAsync(tenant, client));
        Assert.Equal(70, await BalanceAsync(null, student));

        await ReverseAsync(tenant, client, clientEnrollment);
        await ReverseAsync(null, student, studentEnrollment);

        Assert.Equal(0, await BalanceAsync(tenant, client));
        Assert.Equal(0, await BalanceAsync(null, student));
        Assert.Equal(16, await EntriesAsync()); // append-only: 4 awards and 4 linked reversals each, nothing deleted
    }

    [Fact]
    public async Task ARedeliveredAward_AndARedeliveredWithdrawal_ChangeNothing()
    {
        var tenant = TenantId.New();
        var client = GamificationSubject.OfClient(Guid.NewGuid());
        var enrollment = Guid.NewGuid();
        await AwardAsync(tenant, RewardOwner.Studio(tenant), client, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(enrollment));
        await AwardAsync(tenant, RewardOwner.Studio(tenant), client, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(enrollment));
        Assert.Equal(1, await EntriesAsync());

        await ReverseAsync(tenant, client, enrollment);
        await ReverseAsync(tenant, client, enrollment);

        Assert.Equal(2, await EntriesAsync());
        Assert.Equal(0, await BalanceAsync(tenant, client));
    }

    [Fact]
    public async Task Withdrawal_TouchesOnlyItsOwnEnrollment_AndOnlyItsOwnSubject_EvenWhenTheGuidIsShared()
    {
        var tenant = TenantId.New();
        var shared = Guid.NewGuid();
        var client = GamificationSubject.OfClient(shared);
        var actor = GamificationSubject.OfActor(PlatformActorId.From(shared));
        var withdrawn = Guid.NewGuid();
        var other = Guid.NewGuid();
        // The client and the actor share a Guid AND an enrollment id: only the Kind and the tenant tell their rows apart.
        await EarnAsync(tenant, RewardOwner.Studio(tenant), client, withdrawn);
        await EarnAsync(null, RewardOwner.Practitioner(PlatformActorId.New()), actor, withdrawn);
        await EarnAsync(tenant, RewardOwner.Studio(tenant), client, other);

        await ReverseAsync(tenant, client, withdrawn);

        Assert.Equal(70, await BalanceAsync(tenant, client)); // two enrollments of 70, one of them reversed
        Assert.Equal(70, await BalanceAsync(null, actor)); // the actor's same-id enrollment is not the client's
    }
}
