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
    private static readonly BadgeSpec Lotus = BadgeSpec.Create("Lotus", "achievement", "first plan");

    private readonly InMemoryRewardRuleRepository _rules = new();
    private readonly InMemoryPointTransactionRepository _points = new();
    private readonly InMemoryRewardGrantRepository _grants = new();

    private AwardForLearningPlanHandler Awards() =>
        new(new OwnerRewardRuleSource(_rules, new DefaultRewardRuleSource()), new RuleRewardGiver(new AwardPointsHandler(_points), new GrantRuleBadgeHandler(_grants), new GrantRuleFreeClassHandler(_grants), new GrantRuleDiscountHandler(_grants)));

    private ReverseLearningPlanAwardsHandler Reversal() => new(_points);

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

    // ---- the cap: 20 ACTIVE rules per owner (DEC-369 addendum, owner 2026-10-19) ----------------------------------------------------

    private async Task CreateRulesAsync(RewardOwner owner, int count)
    {
        for (var i = 0; i < count; i++)
            await CreatePlanRule(owner, RewardKind.Points, 10 + i);
    }

    private async Task<string> RefusedKeyAsync(RewardOwner owner, RewardTrigger trigger = RewardTrigger.PlanCompleted)
    {
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => new CreateRewardRuleHandler(_rules).HandleAsync(
            new CreateRewardRuleCommand(owner, trigger, 1, RewardKind.Points, 5, null), CancellationToken.None));
        return thrown.Message;
    }

    [Fact]
    public async Task TheTwentiethActiveRuleIsAccepted_TheTwentyFirstIsRefused()
    {
        await CreateRulesAsync(Studio, RewardRule.MaxActivePerOwner - 1);
        await CreatePlanRule(Studio, RewardKind.Points, 99); // the 20th

        Assert.Equal(20, RewardRule.MaxActivePerOwner);
        Assert.Equal("gamification.rule_limit_reached", await RefusedKeyAsync(Studio));
        Assert.Equal(20, _rules.Store.Count(r => r.Owner == Studio));
    }

    [Fact]
    public async Task ADeactivatedRule_DoesNotCount_SoTheOwnerCanMakeAnother()
    {
        await CreateRulesAsync(Studio, RewardRule.MaxActivePerOwner);
        Assert.Equal("gamification.rule_limit_reached", await RefusedKeyAsync(Studio));

        await new DeactivateRewardRuleHandler(_rules).HandleAsync(
            new DeactivateRewardRuleCommand(Studio, _rules.Store.First(r => r.Owner == Studio).Id), CancellationToken.None);
        await CreatePlanRule(Studio, RewardKind.Points, 77);

        Assert.Equal(20, _rules.Store.Count(r => r.Owner == Studio && r.IsActive));
        Assert.Equal(21, _rules.Store.Count(r => r.Owner == Studio));
    }

    [Fact]
    public async Task TheCapIsPerOwner_AnotherOwnerWithTheSameGuidIsNotCounted()
    {
        var shared = Guid.NewGuid();
        var studio = new RewardOwner(RewardOwnerKind.Studio, shared);
        var teacher = new RewardOwner(RewardOwnerKind.Practitioner, shared);
        await CreateRulesAsync(studio, RewardRule.MaxActivePerOwner);

        Assert.Equal("gamification.rule_limit_reached", await RefusedKeyAsync(studio));
        await CreatePlanRule(teacher, RewardKind.Points, 5);

        Assert.Single(_rules.Store, r => r.Owner == teacher);
    }

    [Fact]
    public async Task AtTheCap_AnInvalidRuleIsRefusedForItsOwnReason_NotForTheCount()
    {
        await CreateRulesAsync(Studio, RewardRule.MaxActivePerOwner);

        Assert.Equal("gamification.rule_trigger_not_allowed", await RefusedKeyAsync(Studio, RewardTrigger.Enrolled));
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
        Assert.Equal("achievement", clients.BadgeIconKey);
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
            new UpdateRewardRuleCommand(Studio, id, 1, 0, BadgeSpec.Create("Sun", "moon", null)), CancellationToken.None);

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

    [Fact]
    public async Task AFreeClassRule_GivesOneGrantWithItsVisits_AndARedeliveryGivesNoSecond()
    {
        var ruleId = await CreatePlanRule(Studio, RewardKind.FreeClass, 2);
        var enrollment = Guid.NewGuid();

        await Awards().HandleAsync(Completed(Studio, Client, enrollment), CancellationToken.None);
        await Awards().HandleAsync(Completed(Studio, Client, enrollment), CancellationToken.None);

        var grant = Assert.Single(_grants.Store);
        Assert.Equal(RewardKind.FreeClass, grant.RuleKind);
        Assert.Equal(Tenant, grant.TenantId);
        var raised = Assert.IsType<FlowOS.Modules.Gamification.Domain.Events.RuleFreeClassGranted>(Assert.Single(grant.DomainEvents));
        Assert.Equal((2, ruleId, Client), (raised.Visits, raised.RuleId, raised.Subject));
        Assert.Empty(_points.Store);
    }

    [Fact]
    public async Task AFreeClassForAPlatformActor_IsRefusedByTheDomain_AndGivesNothing()
    {
        Assert.Equal(
            "gamification.subject_tenant_mismatch",
            Assert.Throws<InvalidOperationException>(() =>
                RewardGrant.GrantFreeClassFromRule(Tenant, Student, RewardRuleId.New(), 1, "src", new DateTimeOffset(2026, 11, 16, 10, 0, 0, TimeSpan.Zero))).Message);

        await Awards().HandleAsync(Completed(Teacher, Student, Guid.NewGuid()), CancellationToken.None);
        Assert.Empty(_grants.Store);
    }

    // #8074 — the coupon itself is Payments', made from this event.
    [Fact]
    public async Task ADiscountRule_GivesOneGrantWithItsPercent_AndARedeliveryGivesNoSecond()
    {
        var ruleId = await CreatePlanRule(Studio, RewardKind.Discount, 15);
        var enrollment = Guid.NewGuid();

        await Awards().HandleAsync(Completed(Studio, Client, enrollment), CancellationToken.None);
        await Awards().HandleAsync(Completed(Studio, Client, enrollment), CancellationToken.None);

        var grant = Assert.Single(_grants.Store);
        Assert.True(RewardRule.IsFulfilled(RewardKind.Discount));
        Assert.Equal((RewardKind.Discount, Tenant), (grant.RuleKind, grant.TenantId));
        var raised = Assert.IsType<FlowOS.Modules.Gamification.Domain.Events.RuleDiscountGranted>(Assert.Single(grant.DomainEvents));
        Assert.Equal((15, ruleId, Client), (raised.Percent, raised.RuleId, raised.Subject));
        Assert.Empty(_points.Store);
    }

    [Fact]
    public void ADiscountForAPlatformActor_IsRefusedByTheDomain()
    {
        Assert.Equal(
            "gamification.subject_tenant_mismatch",
            Assert.Throws<InvalidOperationException>(() =>
                RewardGrant.GrantDiscountFromRule(Tenant, Student, RewardRuleId.New(), 10, "src", new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero))).Message);
    }

    // ---- withdrawal -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ACompletedPlan_KeepsItsBadge_WhenTheWithdrawalHandlerRuns()
    {
        // Only an ACTIVE enrollment can be withdrawn and the badge is given at completion, so this cannot happen in the product —
        // the test pins what the handler does if it ever were asked (DEC-369 addendum, owner 2026-10-19: the revocation was deleted).
        await CreatePlanRule(Studio, RewardKind.Badge, 0, Lotus);
        var enrollment = Guid.NewGuid();
        await Awards().HandleAsync(Completed(Studio, Client, enrollment), CancellationToken.None);
        var before = _grants.Store.Single();

        await Reversal().HandleAsync(new ReverseLearningPlanAwardsCommand(Tenant, Client, enrollment), CancellationToken.None);
        await Reversal().HandleAsync(new ReverseLearningPlanAwardsCommand(Tenant, Client, enrollment), CancellationToken.None);

        Assert.Same(before, Assert.Single(_grants.Store));
        Assert.Equal("Lotus", before.BadgeName);
        Assert.Single(before.DomainEvents);
    }

    [Fact]
    public async Task Withdrawal_StillGivesBackThePointsAnEnrollmentEarned_AlongsideABadgeRule()
    {
        await CreatePlanRule(Studio, RewardKind.Badge, 0, Lotus);
        var enrollment = Guid.NewGuid();
        // What an active enrollment has earned before it is withdrawn: the default «enrolled» points.
        await Awards().HandleAsync(
            new AwardForLearningPlanCommand(Tenant, Studio, Client, RewardTrigger.Enrolled, LearningPlanSources.Enrolled(enrollment), "enrolled"),
            CancellationToken.None);
        Assert.Equal(DefaultRewardRuleSource.EnrolledPoints, await _points.GetBalanceAsync(Tenant, Client, CancellationToken.None));

        await Reversal().HandleAsync(new ReverseLearningPlanAwardsCommand(Tenant, Client, enrollment), CancellationToken.None);

        Assert.Equal(0, await _points.GetBalanceAsync(Tenant, Client, CancellationToken.None));
    }

    [Fact]
    public void ARewardGrant_HasNoRevocation_TheDeadBranchWasDeleted()
    {
        var members = typeof(RewardGrant).GetMembers().Select(m => m.Name).ToList();

        Assert.DoesNotContain("Revoke", members);
        Assert.DoesNotContain("RevokedAt", members);
        Assert.DoesNotContain("IsRevoked", members);
    }
}
