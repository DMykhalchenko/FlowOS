using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

internal sealed class InMemoryPointTransactionRepository : IPointTransactionRepository
{
    public readonly List<PointTransaction> Store = [];

    public Task<bool> ExistsBySourceAsync(TenantId? t, GamificationSubject s, string source, CancellationToken ct)
        => Task.FromResult(Store.Any(x => x.TenantId == t && x.Subject == s && x.Source == source));

    public Task<int> GetBalanceAsync(TenantId? t, GamificationSubject s, CancellationToken ct)
        => Task.FromResult(Store.Where(x => x.TenantId == t && x.Subject == s).Sum(x => x.Delta));

    public Task<IReadOnlyList<PointTransaction>> GetBySourcePrefixesAsync(TenantId? t, GamificationSubject s, IReadOnlyList<string> prefixes, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PointTransaction>>(
            Store.Where(x => x.TenantId == t && x.Subject == s && prefixes.Any(p => x.Source.StartsWith(p, StringComparison.Ordinal))).ToList());

    public Task<IReadOnlyList<PointTransaction>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PointTransaction>>(Store.Where(x => x.Subject == GamificationSubject.OfActor(actorId)).ToList());

    public Task<IReadOnlyList<LeaderboardEntryDto>> GetLeaderboardAsync(TenantId t, int topN, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<LeaderboardEntryDto>>([]);

    public Task AddAsync(PointTransaction tx, CancellationToken ct) { Store.Add(tx); return Task.CompletedTask; }

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class StubRewardRuleSource(params ResolvedRewardRule[] rules) : IRewardRuleSource
{
    public RewardOwner? LastOwner { get; private set; }
    public RewardTrigger? LastTrigger { get; private set; }

    public Task<IReadOnlyList<ResolvedRewardRule>> GetRulesAsync(RewardOwner owner, RewardTrigger trigger, CancellationToken ct)
    {
        LastOwner = owner;
        LastTrigger = trigger;
        return Task.FromResult<IReadOnlyList<ResolvedRewardRule>>(rules);
    }
}

// #6571, DEC-154 item 5, DEC-248 — what a learning plan's triggers earn, for a studio's client and for a teacher's student, and
// the reversal when an enrollment is withdrawn.
public sealed class LearningPlanAwardsTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly GamificationSubject Client = GamificationSubject.OfClient(Guid.NewGuid());
    private static readonly GamificationSubject Student = GamificationSubject.OfActor(PlatformActorId.New());
    private static readonly RewardOwner Studio = RewardOwner.Studio(Tenant);
    private static readonly RewardOwner Teacher = RewardOwner.Practitioner(PlatformActorId.New());

    private static AwardForLearningPlanHandler AwardHandler(
        InMemoryPointTransactionRepository repo, IRewardRuleSource rules, InMemoryRewardGrantRepository? grants = null) =>
        new(rules, new RuleRewardGiver(new AwardPointsHandler(repo), new GrantRuleBadgeHandler(grants ?? new InMemoryRewardGrantRepository()), new GrantRuleFreeClassHandler(grants ?? new InMemoryRewardGrantRepository())));

    private static ResolvedRewardRule PointsRule(int points, RewardRuleId? id = null) => new(id, RewardKind.Points, points, null);

    private static AwardForLearningPlanCommand Award(TenantId? tenant, RewardOwner owner, GamificationSubject subject, RewardTrigger trigger, string source) =>
        new(tenant, owner, subject, trigger, source, "r");

    [Theory]
    [InlineData(RewardTrigger.Enrolled, DefaultRewardRuleSource.EnrolledPoints, 10)]
    [InlineData(RewardTrigger.StepCompleted, DefaultRewardRuleSource.StepCompletedPoints, 5)]
    [InlineData(RewardTrigger.PlanCompleted, DefaultRewardRuleSource.PlanCompletedPoints, 50)]
    public async Task DefaultRules_AreTheNumbersTheConsumersAlreadyAwarded(RewardTrigger trigger, int points, int expected)
    {
        var rules = await new DefaultRewardRuleSource().GetRulesAsync(Studio, trigger, CancellationToken.None);

        var rule = Assert.Single(rules);
        Assert.Null(rule.RuleId);
        Assert.Equal(RewardKind.Points, rule.Kind);
        Assert.Equal(expected, rule.Value);
        Assert.Equal(expected, points);
    }

    [Fact]
    public async Task AStudiosClient_EarnsUnderTheStudiosTenant()
    {
        var repo = new InMemoryPointTransactionRepository();

        await AwardHandler(repo, new DefaultRewardRuleSource()).HandleAsync(
            Award(Tenant, Studio, Client, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(Guid.NewGuid())), CancellationToken.None);

        var entry = Assert.Single(repo.Store);
        Assert.Equal(Tenant, entry.TenantId);
        Assert.Equal(Client, entry.Subject);
        Assert.Equal(10, entry.Delta);
    }

    [Fact]
    public async Task ATeachersStudent_EarnsToo_WithNoTenant()
    {
        var repo = new InMemoryPointTransactionRepository();

        await AwardHandler(repo, new DefaultRewardRuleSource()).HandleAsync(
            Award(null, Teacher, Student, RewardTrigger.StepCompleted, LearningPlanSources.Step(Guid.NewGuid(), Guid.NewGuid())), CancellationToken.None);

        var entry = Assert.Single(repo.Store);
        Assert.Null(entry.TenantId);
        Assert.Equal(Student, entry.Subject);
        Assert.Equal(5, entry.Delta);
    }

    [Fact]
    public async Task TheAward_IsDecidedByTheRuleSource_AskedWithThePlanOwnerAndTheTrigger()
    {
        var repo = new InMemoryPointTransactionRepository();
        var rules = new StubRewardRuleSource(PointsRule(777));

        await AwardHandler(repo, rules).HandleAsync(
            Award(null, Teacher, Student, RewardTrigger.PlanCompleted, LearningPlanSources.PlanCompleted(Guid.NewGuid())), CancellationToken.None);

        Assert.Equal(Teacher, rules.LastOwner);
        Assert.Equal(RewardTrigger.PlanCompleted, rules.LastTrigger);
        Assert.Equal(777, Assert.Single(repo.Store).Delta);
    }

    [Fact]
    public async Task ARedeliveredTrigger_AwardsOnce()
    {
        var repo = new InMemoryPointTransactionRepository();
        var handler = AwardHandler(repo, new DefaultRewardRuleSource());
        var command = Award(Tenant, Studio, Client, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(Guid.NewGuid()));

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Single(repo.Store);
    }

    [Fact]
    public async Task NoRule_AwardsNothing()
    {
        var repo = new InMemoryPointTransactionRepository();

        await AwardHandler(repo, new StubRewardRuleSource()).HandleAsync(
            Award(Tenant, Studio, Client, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(Guid.NewGuid())), CancellationToken.None);

        Assert.Empty(repo.Store);
    }

    [Fact]
    public async Task TwoStoredRulesOnOneTrigger_AreTwoEntries_EachKeyedByItsRule_ThatARedeliveryDoesNotDuplicate()
    {
        var repo = new InMemoryPointTransactionRepository();
        var first = RewardRuleId.New();
        var second = RewardRuleId.New();
        var handler = AwardHandler(repo, new StubRewardRuleSource(PointsRule(10, first), PointsRule(3, second)));
        var source = LearningPlanSources.Enrolled(Guid.NewGuid());
        var command = Award(Tenant, Studio, Client, RewardTrigger.Enrolled, source);

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(2, repo.Store.Count);
        Assert.Equal(
            new[] { LearningPlanSources.ForRule(source, first), LearningPlanSources.ForRule(source, second) }.Order().ToArray(),
            repo.Store.Select(x => x.Source).Order().ToArray());
        Assert.Equal(13, await repo.GetBalanceAsync(Tenant, Client, CancellationToken.None));
    }

    [Fact]
    public async Task ARuleAddedOrSwitchedOffLater_NeverMakesAnotherRulesAwardCollide()
    {
        var repo = new InMemoryPointTransactionRepository();
        var ruleA = RewardRuleId.New();
        var ruleB = RewardRuleId.New();
        var source = LearningPlanSources.PlanCompleted(Guid.NewGuid());
        var command = Award(Tenant, Studio, Client, RewardTrigger.PlanCompleted, source);

        // Rule A alone fired for this fact; later A is switched off and B is the only rule left. B's award is keyed by B, so the source
        // A recorded does not block it — a position in the list (the first rule keeping the plain source) would have.
        await AwardHandler(repo, new StubRewardRuleSource(PointsRule(10, ruleA))).HandleAsync(command, CancellationToken.None);
        await AwardHandler(repo, new StubRewardRuleSource(PointsRule(7, ruleB))).HandleAsync(command, CancellationToken.None);

        Assert.Equal(17, await repo.GetBalanceAsync(Tenant, Client, CancellationToken.None));
        Assert.Equal(2, repo.Store.Count);
    }

    [Fact]
    public async Task ADefaultRule_KeepsThePlainSource_SoAnAwardRecordedBeforeRulesExistedStaysIdempotent()
    {
        var repo = new InMemoryPointTransactionRepository();
        var source = LearningPlanSources.Enrolled(Guid.NewGuid());
        var command = Award(Tenant, Studio, Client, RewardTrigger.Enrolled, source);
        await repo.AddAsync(PointTransaction.Award(Tenant, Client, 10, source, "enrolled", DateTimeOffset.UtcNow), CancellationToken.None);

        await AwardHandler(repo, new DefaultRewardRuleSource()).HandleAsync(command, CancellationToken.None);

        Assert.Single(repo.Store);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASubjectOfTheOtherShape_IsRefused_BeforeAnythingIsWritten(bool studioOwner)
    {
        var repo = new InMemoryPointTransactionRepository();
        var (tenant, owner, wrongSubject) = studioOwner ? ((TenantId?)Tenant, Studio, Student) : (null, Teacher, Client);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => AwardHandler(repo, new DefaultRewardRuleSource())
            .HandleAsync(Award(tenant, owner, wrongSubject, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(Guid.NewGuid())), CancellationToken.None));

        Assert.Equal("gamification.rule_subject_owner_mismatch", thrown.Message);
        Assert.Empty(repo.Store);
    }

    [Fact]
    public async Task AStepCompletedByTheAutomaticCredit_AndAClassAttended_AreTwoFacts_NeverOneAwardTwice()
    {
        var enrollment = Guid.NewGuid();
        var step = Guid.NewGuid();
        var occurrenceSource = $"occurrence:{Guid.NewGuid()}:{Client.Id}";
        var repo = new InMemoryPointTransactionRepository();
        var points = new AwardPointsHandler(repo);

        await AwardHandler(repo, new DefaultRewardRuleSource()).HandleAsync(
            Award(Tenant, Studio, Client, RewardTrigger.StepCompleted, LearningPlanSources.Step(enrollment, step)), CancellationToken.None);
        await points.HandleAsync(new AwardPointsCommand(Tenant, Client, 20, occurrenceSource, "attended"), CancellationToken.None);

        Assert.NotEqual(LearningPlanSources.Step(enrollment, step), occurrenceSource);
        Assert.Equal(2, repo.Store.Count);
        Assert.NotEqual(LearningPlanSources.Step(enrollment, step), LearningPlanSources.Step(enrollment, Guid.NewGuid()));
    }

    private static async Task<(InMemoryPointTransactionRepository Repo, Guid Enrollment, ReverseLearningPlanAwardsHandler Reverse)> AnEnrollmentThatEarned(
        TenantId? tenant, RewardOwner owner, GamificationSubject subject)
    {
        var repo = new InMemoryPointTransactionRepository();
        var enrollment = Guid.NewGuid();
        var award = AwardHandler(repo, new DefaultRewardRuleSource());
        await award.HandleAsync(Award(tenant, owner, subject, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(enrollment)), CancellationToken.None);
        await award.HandleAsync(Award(tenant, owner, subject, RewardTrigger.StepCompleted, LearningPlanSources.Step(enrollment, Guid.NewGuid())), CancellationToken.None);
        await award.HandleAsync(Award(tenant, owner, subject, RewardTrigger.StepCompleted, LearningPlanSources.Step(enrollment, Guid.NewGuid())), CancellationToken.None);
        await award.HandleAsync(Award(tenant, owner, subject, RewardTrigger.PlanCompleted, LearningPlanSources.PlanCompleted(enrollment)), CancellationToken.None);
        return (repo, enrollment, new ReverseLearningPlanAwardsHandler(repo));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Withdrawal_GivesBackEverythingTheEnrollmentEarned_ForAClientAndForAStudent(bool studio)
    {
        var tenant = studio ? Tenant : (TenantId?)null;
        var subject = studio ? Client : Student;
        var (repo, enrollment, reverse) = await AnEnrollmentThatEarned(tenant, studio ? Studio : Teacher, subject);
        Assert.Equal(10 + 5 + 5 + 50, await repo.GetBalanceAsync(tenant, subject, CancellationToken.None));

        await reverse.HandleAsync(new ReverseLearningPlanAwardsCommand(tenant, subject, enrollment), CancellationToken.None);

        Assert.Equal(0, await repo.GetBalanceAsync(tenant, subject, CancellationToken.None));
        var reversals = repo.Store.Where(x => LearningPlanSources.IsReversal(x.Source)).ToList();
        Assert.Equal(4, reversals.Count);
        Assert.All(reversals, r => Assert.True(r.Delta < 0));
        // Append-only: nothing was deleted, and every reversal is linked to the entry it undoes by its source.
        Assert.Equal(8, repo.Store.Count);
        Assert.All(reversals, r => Assert.Contains(repo.Store, o => LearningPlanSources.Reversal(o.Source) == r.Source));
    }

    [Fact]
    public async Task ARedeliveredWithdrawal_ReversesOnce()
    {
        var (repo, enrollment, reverse) = await AnEnrollmentThatEarned(Tenant, Studio, Client);
        var command = new ReverseLearningPlanAwardsCommand(Tenant, Client, enrollment);

        await reverse.HandleAsync(command, CancellationToken.None);
        await reverse.HandleAsync(command, CancellationToken.None);

        Assert.Equal(4, repo.Store.Count(x => LearningPlanSources.IsReversal(x.Source)));
        Assert.Equal(0, await repo.GetBalanceAsync(Tenant, Client, CancellationToken.None));
    }

    [Fact]
    public async Task Withdrawal_TouchesOnlyThatEnrollment_AndOnlyThatSubject()
    {
        var (repo, enrollment, reverse) = await AnEnrollmentThatEarned(Tenant, Studio, Client);
        var award = AwardHandler(repo, new DefaultRewardRuleSource());
        var other = Guid.NewGuid();
        await award.HandleAsync(Award(Tenant, Studio, Client, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(other)), CancellationToken.None);
        // A different subject whose enrollment happens to be the same one (a CRM client and an actor may share a Guid).
        var sameGuidActor = GamificationSubject.OfActor(PlatformActorId.From(Client.Id));
        await award.HandleAsync(Award(null, Teacher, sameGuidActor, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(enrollment)), CancellationToken.None);

        await reverse.HandleAsync(new ReverseLearningPlanAwardsCommand(Tenant, Client, enrollment), CancellationToken.None);

        Assert.Equal(10, await repo.GetBalanceAsync(Tenant, Client, CancellationToken.None));
        Assert.Equal(10, await repo.GetBalanceAsync(null, sameGuidActor, CancellationToken.None));
    }

    [Fact]
    public async Task AWithdrawalWithNothingToReverse_IsAQuietNoOp()
    {
        var repo = new InMemoryPointTransactionRepository();

        await new ReverseLearningPlanAwardsHandler(repo).HandleAsync(
            new ReverseLearningPlanAwardsCommand(Tenant, Client, Guid.NewGuid()), CancellationToken.None);

        Assert.Empty(repo.Store);
    }

    [Fact]
    public void AnEnrollmentsPrefixes_NameItsThreeKindsOfAward_AndASeparatorAfterTheStepKey()
    {
        var id = Guid.NewGuid();

        var prefixes = LearningPlanSources.PrefixesOf(id);

        Assert.Equal([$"enrolled:{id}", $"completed:{id}", $"step:{id}:"], prefixes);
    }
}
