using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// #7397 — the owner creates, edits and deactivates their rules, the rules decide what a learning plan gives, and a withdrawal takes
// back what a plan-based rule gave. Real aggregates and in-memory repositories that match on Kind AND Id, no mocking framework.
public sealed class RewardRuleHandlersTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly RewardOwner Studio = RewardOwner.Studio(Tenant);
    private static readonly RewardOwner Teacher = RewardOwner.Practitioner(PlatformActorId.New());
    private static readonly GamificationSubject Client = GamificationSubject.OfClient(Guid.NewGuid());
    private static readonly GamificationSubject Student = GamificationSubject.OfActor(PlatformActorId.New());
    private static readonly BadgeSpec Lotus = BadgeSpec.Create("Lotus", "lotus", "first plan");

    private readonly InMemoryRewardRuleRepository _rules = new();
    private readonly InMemoryPointTransactionRepository _points = new();
    private readonly InMemoryRewardGrantRepository _grants = new();

    private AwardForLearningPlanHandler Awards() =>
        new(new OwnerRewardRuleSource(_rules, new DefaultRewardRuleSource()), new AwardPointsHandler(_points), new GrantRuleBadgeHandler(_grants));

    private ReverseLearningPlanAwardsHandler Reversal() => new(_points, _grants);

    private async Task<RewardRuleId> CreatePlanRule(RewardOwner owner, RewardKind kind, int value, BadgeSpec? badge = null) =>
        await new CreateRewardRuleHandler(_rules).HandleAsync(
            new CreateRewardRuleCommand(owner, RewardTrigger.PlanCompleted, 1, kind, value, badge), CancellationToken.None);

    private static AwardForLearningPlanCommand Completed(RewardOwner owner, GamificationSubject subject, Guid enrollment) =>
        new(owner.TenantId, owner, subject, RewardTrigger.PlanCompleted, LearningPlanSources.PlanCompleted(enrollment), "path_completed");

    [Fact]
    public async Task AnOwnerCreatesARule_AndReadsItBack()
    {
        var id = await CreatePlanRule(Studio, RewardKind.Points, 80);

        var listed = Assert.Single(await new GetOwnerRewardRulesQueryHandler(_rules)
            .HandleAsync(new GetOwnerRewardRulesQuery(Studio, IncludeInactive: false), CancellationToken.None));
        Assert.Equal(id.Value, listed.Id);
        Assert.Equal(80, listed.Value);
        Assert.Equal(RewardTrigger.PlanCompleted, listed.Trigger);
    }

    [Fact]
    public async Task AnOwnerReadsOnlyTheirOwnRules_EvenWhenAnotherOwnersIdIsTheSameGuid()
    {
        var actor = PlatformActorId.New();
        var teacherOwner = RewardOwner.Practitioner(actor);
        var studioWithTheSameGuid = new RewardOwner(RewardOwnerKind.Studio, actor.Value);
        await CreatePlanRule(teacherOwner, RewardKind.Points, 11);
        await CreatePlanRule(studioWithTheSameGuid, RewardKind.Points, 22);
        var read = new GetOwnerRewardRulesQueryHandler(_rules);

        var teachers = await read.HandleAsync(new GetOwnerRewardRulesQuery(teacherOwner, true), CancellationToken.None);
        var studios = await read.HandleAsync(new GetOwnerRewardRulesQuery(studioWithTheSameGuid, true), CancellationToken.None);

        Assert.Equal(11, Assert.Single(teachers).Value);
        Assert.Equal(22, Assert.Single(studios).Value);
    }

    [Fact]
    public async Task OnlyTheOwnerCanEditOrDeactivate_AndAnotherOwnerSimplyDoesNotSeeTheRule()
    {
        var id = await CreatePlanRule(Studio, RewardKind.Points, 50);
        var stranger = RewardOwner.Studio(TenantId.New());
        // The strongest stranger: a teacher whose actor id IS the studio's tenant Guid (ADR-0019).
        var sameGuid = new RewardOwner(RewardOwnerKind.Practitioner, Tenant.Value);

        foreach (var other in new[] { stranger, sameGuid, Teacher })
        {
            var update = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new UpdateRewardRuleHandler(_rules).HandleAsync(new UpdateRewardRuleCommand(other, id, 1, 99, null), CancellationToken.None));
            var deactivate = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new DeactivateRewardRuleHandler(_rules).HandleAsync(new DeactivateRewardRuleCommand(other, id), CancellationToken.None));
            Assert.Equal("gamification.rule_not_found", update.Message);
            Assert.Equal("gamification.rule_not_found", deactivate.Message);
        }

        var rule = Assert.Single(_rules.Store);
        Assert.Equal(50, rule.Value);
        Assert.True(rule.IsActive);
    }

    [Fact]
    public async Task TheOwnerEditsAndDeactivatesTheirRule()
    {
        var id = await CreatePlanRule(Studio, RewardKind.Points, 50);

        await new UpdateRewardRuleHandler(_rules).HandleAsync(new UpdateRewardRuleCommand(Studio, id, 1, 60, null), CancellationToken.None);
        Assert.Equal(60, _rules.Store.Single().Value);

        await new DeactivateRewardRuleHandler(_rules).HandleAsync(new DeactivateRewardRuleCommand(Studio, id), CancellationToken.None);
        Assert.False(_rules.Store.Single().IsActive);
        Assert.Empty(await new GetOwnerRewardRulesQueryHandler(_rules).HandleAsync(new GetOwnerRewardRulesQuery(Studio, false), CancellationToken.None));
        Assert.Single(await new GetOwnerRewardRulesQueryHandler(_rules).HandleAsync(new GetOwnerRewardRulesQuery(Studio, true), CancellationToken.None));
    }

    // ---- what a trigger gives: the owner's rules, the defaults only for an owner who never made one -----------------------------

    [Fact]
    public async Task AnOwnerWhoNeverMadeARule_GetsTheDefault()
    {
        await Awards().HandleAsync(Completed(Studio, Client, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(DefaultRewardRuleSource.PlanCompletedPoints, Assert.Single(_points.Store).Delta);
    }

    [Fact]
    public async Task AnOwnersRule_ReplacesTheDefault_NeverAddsToIt()
    {
        var id = await CreatePlanRule(Studio, RewardKind.Points, 80);
        var enrollment = Guid.NewGuid();

        await Awards().HandleAsync(Completed(Studio, Client, enrollment), CancellationToken.None);

        var entry = Assert.Single(_points.Store);
        Assert.Equal(80, entry.Delta);
        Assert.Equal(LearningPlanSources.ForRule(LearningPlanSources.PlanCompleted(enrollment), id), entry.Source);
    }

    [Fact]
    public async Task SwitchingTheOnlyRuleOff_SwitchesTheAwardOff_TheDefaultDoesNotComeBack()
    {
        var id = await CreatePlanRule(Studio, RewardKind.Points, 80);
        await new DeactivateRewardRuleHandler(_rules).HandleAsync(new DeactivateRewardRuleCommand(Studio, id), CancellationToken.None);

        await Awards().HandleAsync(Completed(Studio, Client, Guid.NewGuid()), CancellationToken.None);

        Assert.Empty(_points.Store);
    }

    [Fact]
    public async Task AnotherOwnersRule_NeverChangesWhatThisOwnerGives()
    {
        await CreatePlanRule(RewardOwner.Studio(TenantId.New()), RewardKind.Points, 999);
        await CreatePlanRule(new RewardOwner(RewardOwnerKind.Practitioner, Tenant.Value), RewardKind.Points, 888);

        await Awards().HandleAsync(Completed(Studio, Client, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(DefaultRewardRuleSource.PlanCompletedPoints, Assert.Single(_points.Store).Delta);
    }

    [Fact]
    public async Task ARuleOnOnePlanTrigger_DoesNotTouchTheDefaultsOfTheOthers()
    {
        await CreatePlanRule(Studio, RewardKind.Points, 80);

        await Awards().HandleAsync(
            new AwardForLearningPlanCommand(Tenant, Studio, Client, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(Guid.NewGuid()), "enrolled"),
            CancellationToken.None);

        Assert.Equal(DefaultRewardRuleSource.EnrolledPoints, Assert.Single(_points.Store).Delta);
    }

    [Fact]
    public async Task ABadgeRule_GivesTheBadge_ToAStudiosClient_AndATeachersStudent()
    {
        await CreatePlanRule(Studio, RewardKind.Badge, 0, Lotus);
        await CreatePlanRule(Teacher, RewardKind.Badge, 0, Lotus);

        await Awards().HandleAsync(Completed(Studio, Client, Guid.NewGuid()), CancellationToken.None);
        await Awards().HandleAsync(Completed(Teacher, Student, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(2, _grants.Store.Count);
        Assert.Empty(_points.Store);
        var clients = Assert.Single(_grants.Store, g => g.Subject == Client);
        Assert.Equal(Tenant, clients.TenantId);
        Assert.Null(clients.RewardId);
        Assert.Equal("Lotus", clients.BadgeName);
        Assert.Equal("lotus", clients.BadgeIconKey);
        Assert.Equal(0, clients.PointsSpent);
        var students = Assert.Single(_grants.Store, g => g.Subject == Student);
        Assert.Null(students.TenantId);
    }

    [Fact]
    public async Task ARedeliveredFact_GivesTheBadgeOnce()
    {
        await CreatePlanRule(Studio, RewardKind.Badge, 0, Lotus);
        var command = Completed(Studio, Client, Guid.NewGuid());

        await Awards().HandleAsync(command, CancellationToken.None);
        await Awards().HandleAsync(command, CancellationToken.None);

        Assert.Single(_grants.Store);
    }

    [Fact]
    public async Task EditingARuleLater_NeverRewritesABadgeAlreadyGiven()
    {
        var id = await CreatePlanRule(Studio, RewardKind.Badge, 0, Lotus);
        await Awards().HandleAsync(Completed(Studio, Client, Guid.NewGuid()), CancellationToken.None);

        await new UpdateRewardRuleHandler(_rules).HandleAsync(
            new UpdateRewardRuleCommand(Studio, id, 1, 0, BadgeSpec.Create("Sun", "sun", null)), CancellationToken.None);

        Assert.Equal("Lotus", _grants.Store.Single().BadgeName);
    }

    [Fact]
    public async Task APointsRuleAndABadgeRuleOnOneTrigger_BothFire_EachUnderItsOwnKey()
    {
        await CreatePlanRule(Studio, RewardKind.Points, 30);
        await CreatePlanRule(Studio, RewardKind.Badge, 0, Lotus);

        await Awards().HandleAsync(Completed(Studio, Client, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(30, Assert.Single(_points.Store).Delta);
        Assert.Single(_grants.Store);
    }

    [Theory]
    [InlineData(RewardKind.FreeClass, 1)]
    [InlineData(RewardKind.Discount, 15)]
    public async Task AFreeClassOrADiscountRule_IsStored_ButGivesNothingYet(RewardKind kind, int value)
    {
        await CreatePlanRule(Studio, kind, value);

        await Awards().HandleAsync(Completed(Studio, Client, Guid.NewGuid()), CancellationToken.None);

        Assert.Single(_rules.Store);
        Assert.Empty(_points.Store);
        Assert.Empty(_grants.Store);
    }

    // ---- withdrawal -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Withdrawal_RevokesTheBadgeARuleGave_AndGivesBackItsPoints_Once()
    {
        await CreatePlanRule(Studio, RewardKind.Badge, 0, Lotus);
        await CreatePlanRule(Studio, RewardKind.Points, 30);
        var enrollment = Guid.NewGuid();
        await Awards().HandleAsync(Completed(Studio, Client, enrollment), CancellationToken.None);
        var command = new ReverseLearningPlanAwardsCommand(Tenant, Client, enrollment);

        await Reversal().HandleAsync(command, CancellationToken.None);
        await Reversal().HandleAsync(command, CancellationToken.None);

        var grant = Assert.Single(_grants.Store);
        Assert.True(grant.IsRevoked);
        Assert.Equal(0, await _points.GetBalanceAsync(Tenant, Client, CancellationToken.None));
        Assert.Equal(2, _points.Store.Count);
        // A revoked grant stays as the record, and a redelivered withdrawal raised its event once.
        Assert.Single(grant.DomainEvents, e => e is FlowOS.Modules.Gamification.Domain.Events.RuleRewardRevoked);
    }

    [Fact]
    public async Task Withdrawal_TouchesOnlyThatEnrollmentsBadge_AndOnlyThatSubjects()
    {
        await CreatePlanRule(Studio, RewardKind.Badge, 0, Lotus);
        var withdrawn = Guid.NewGuid();
        var kept = Guid.NewGuid();
        await Awards().HandleAsync(Completed(Studio, Client, withdrawn), CancellationToken.None);
        await Awards().HandleAsync(Completed(Studio, Client, kept), CancellationToken.None);
        // The same Guid as the client, but a platform actor: a different subject (ADR-0019).
        var sameGuidActor = GamificationSubject.OfActor(PlatformActorId.From(Client.Id));
        await CreatePlanRule(Teacher, RewardKind.Badge, 0, Lotus);
        await Awards().HandleAsync(Completed(Teacher, sameGuidActor, withdrawn), CancellationToken.None);

        await Reversal().HandleAsync(new ReverseLearningPlanAwardsCommand(Tenant, Client, withdrawn), CancellationToken.None);

        Assert.Equal(3, _grants.Store.Count);
        Assert.Single(_grants.Store, g => g.IsRevoked);
        Assert.StartsWith(LearningPlanSources.PlanCompleted(withdrawn), _grants.Store.Single(g => g.IsRevoked).Source, StringComparison.Ordinal);
        Assert.All(_grants.Store.Where(g => g.Subject != Client || !g.Source.Contains(withdrawn.ToString())), g => Assert.False(g.IsRevoked));
    }

    [Fact]
    public void ARedemptionOfAPricedReward_CannotBeRevoked()
    {
        var grant = RewardGrant.Grant(Tenant, Client, RewardId.New(), 10, "shop:1", DateTimeOffset.UtcNow);

        var thrown = Assert.Throws<InvalidOperationException>(() => grant.Revoke(DateTimeOffset.UtcNow));

        Assert.Equal("gamification.grant_not_revocable", thrown.Message);
    }
}
