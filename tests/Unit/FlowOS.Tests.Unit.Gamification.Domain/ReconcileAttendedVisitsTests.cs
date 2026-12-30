using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// #7398 (DEC-248 item 8, DEC-369 addendum A) — a sealed class reconciles the attended-visit ledger, and attending gives what it gives:
// FirstAttendance, TenAttendances and the owner's «N attendances» rules, counted from the rule's creation and fired once per (rule, person).
public sealed class ReconcileAttendedVisitsTests
{
    private static readonly DateTimeOffset RuleMade = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly RewardOwner Studio = RewardOwner.Studio(Tenant);
    private static readonly RewardOwner Teacher = RewardOwner.Practitioner(PlatformActorId.New());
    private static readonly RewardOwner OtherTeacher = RewardOwner.Practitioner(PlatformActorId.New());
    private static readonly GamificationSubject Anna = GamificationSubject.OfClient(Guid.NewGuid());
    private static readonly GamificationSubject Bohdan = GamificationSubject.OfClient(Guid.NewGuid());
    private static readonly GamificationSubject Student = GamificationSubject.OfActor(PlatformActorId.New());
    private static readonly BadgeSpec Lotus = BadgeSpec.Create("Три заняття", "attendance", null);

    private readonly InMemoryAttendedVisitRepository _visits = new();
    private DateTimeOffset _now = RuleMade.AddDays(30);
    private readonly InMemoryRewardRuleRepository _rules = new();
    private readonly InMemoryPointTransactionRepository _points = new();
    private readonly InMemoryRewardGrantRepository _grants = new();
    private readonly InMemoryAchievementRepository _achievements = new();

    private ReconcileAttendedVisitsHandler Handler() => new(
        _visits,
        new OwnerRewardRuleSource(_rules, new DefaultRewardRuleSource()),
        new RuleRewardGiver(new AwardPointsHandler(_points), new GrantRuleBadgeHandler(_grants), new GrantRuleFreeClassHandler(_grants), new GrantRuleDiscountHandler(_grants)),
        new UnlockAchievementHandler(_achievements),
        new FixedClock(_now),
        new TestStreakZone());

    private RewardRule Rule(RewardOwner owner, int threshold, RewardKind kind = RewardKind.Points, int value = 40, BadgeSpec? badge = null)
    {
        var rule = RewardRule.Create(owner, RewardTrigger.Attendances, threshold, kind, value, badge, RuleMade);
        _rules.Store.Add(rule);
        return rule;
    }

    private Task Attend(RewardOwner owner, DateTimeOffset heldAt, params GamificationSubject[] present) =>
        AttendClass(owner, Guid.NewGuid(), heldAt, present);

    private Task AttendClass(RewardOwner owner, Guid occurrence, DateTimeOffset heldAt, params GamificationSubject[] present) =>
        Handler().HandleAsync(new ReconcileAttendedVisitsCommand(owner, occurrence, heldAt, present), CancellationToken.None);

    private bool Holds(GamificationSubject subject, AchievementType type) =>
        _achievements.Store.Any(a => a.Subject == subject && a.Type == type && a.IsUnlocked);

    [Fact]
    public async Task EveryPresentStudent_GetsAVisitAndFirstAttendance_AndNobodyElseDoes()
    {
        var occurrence = Guid.NewGuid();

        await AttendClass(Studio, occurrence, RuleMade.AddDays(1), Anna);

        var visit = Assert.Single(_visits.Store);
        Assert.Equal(Anna, visit.Subject);
        Assert.Equal(Tenant, visit.TenantId);
        Assert.True(Holds(Anna, AchievementType.FirstAttendance));
        Assert.Equal(AttendedVisit.SourceOf(occurrence, Anna), Assert.Single(_achievements.Store).TriggerRef);
        Assert.False(Holds(Bohdan, AchievementType.FirstAttendance));
    }

    [Fact]
    public async Task ARedeliveredSeal_RecordsAndGivesNothingTwice()
    {
        Rule(Studio, threshold: 1);
        var occurrence = Guid.NewGuid();

        await AttendClass(Studio, occurrence, RuleMade.AddDays(1), Anna);
        await AttendClass(Studio, occurrence, RuleMade.AddDays(1), Anna);

        Assert.Single(_visits.Store);
        Assert.Single(_achievements.Store);
        Assert.Single(_points.Store);
    }

    [Fact]
    public async Task TenAttendances_IsHeldFromTheTenthLiveVisit()
    {
        for (var i = 0; i < 9; i++)
            await Attend(Teacher, RuleMade.AddDays(i), Student);
        Assert.False(Holds(Student, AchievementType.TenAttendances));

        await Attend(Teacher, RuleMade.AddDays(9), Student);

        Assert.True(Holds(Student, AchievementType.TenAttendances));
        Assert.True(Holds(Student, AchievementType.FirstAttendance));
    }

    // The owner's tests, word for word (DEC-369 addendum A): a visit before the rule does not count; the Nth after it gives the reward; the
    // N+1st gives nothing.
    [Fact]
    public async Task ARuleOfThree_CountsOnlyFromItsCreation_FiresOnTheThird_AndNeverAgain()
    {
        var rule = Rule(Studio, threshold: 3);

        await Attend(Studio, RuleMade.AddDays(-1), Anna);
        await Attend(Studio, RuleMade.AddDays(1), Anna);
        await Attend(Studio, RuleMade.AddDays(2), Anna);
        Assert.Empty(_points.Store);

        await Attend(Studio, RuleMade.AddDays(3), Anna);
        var award = Assert.Single(_points.Store);
        Assert.Equal(40, award.Delta);
        Assert.Equal(Anna, award.Subject);
        Assert.Equal(AttendanceSources.ForRule(new ResolvedRewardRule(rule.Id, rule.Kind, rule.Value, null)), award.Source);

        await Attend(Studio, RuleMade.AddDays(4), Anna);
        Assert.Single(_points.Store);
    }

    // #7335, DEC-403 + DEC-369 addendum A — a streak of N weeks counts calendar weeks in a row from the rule's creation, fires on the Nth,
    // and never again.
    [Fact]
    public async Task AStreakRuleOfThreeWeeks_FiresOnTheThirdWeekInARow_OnlyFromItsCreation_AndOnce()
    {
        var made = new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero);
        var rule = RewardRule.Create(Studio, RewardTrigger.StreakWeeks, 3, RewardKind.Points, 70, null, made);
        _rules.Store.Add(rule);

        async Task VisitWeek(int week)
        {
            var heldAt = made.AddDays(7 * week + 1);
            _now = heldAt.AddHours(2);
            await Attend(Studio, heldAt, Anna);
        }

        await VisitWeek(-1);
        await VisitWeek(0);
        await VisitWeek(1);
        Assert.Empty(_points.Store);

        await VisitWeek(2);
        var award = Assert.Single(_points.Store);
        Assert.Equal(70, award.Delta);
        Assert.Equal(AttendanceSources.ForStreakRule(new ResolvedRewardRule(rule.Id, rule.Kind, rule.Value, null)), award.Source);

        await VisitWeek(3);
        Assert.Single(_points.Store);
    }

    // A teacher's streak counts only weeks with that teacher's classes; another owner's weeks fill the person's own streak, not the rule's.
    [Fact]
    public async Task ATeachersStreakRule_CountsOnlyWeeksOfThatTeachersClasses()
    {
        var made = new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero);
        _rules.Store.Add(RewardRule.Create(Teacher, RewardTrigger.StreakWeeks, 2, RewardKind.Points, 70, null, made));

        _now = made.AddDays(1).AddHours(2);
        await Attend(OtherTeacher, made.AddDays(1), Student);
        _now = made.AddDays(8).AddHours(2);
        await Attend(Teacher, made.AddDays(8), Student);

        Assert.Empty(_points.Store);
    }

    [Fact]
    public async Task AStreakBrokenByAnEmptyWeek_DoesNotFire()
    {
        var made = new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero);
        _rules.Store.Add(RewardRule.Create(Studio, RewardTrigger.StreakWeeks, 2, RewardKind.Points, 70, null, made));

        _now = made.AddDays(1).AddHours(2);
        await Attend(Studio, made.AddDays(1), Anna);
        _now = made.AddDays(15).AddHours(2);
        await Attend(Studio, made.AddDays(15), Anna);

        Assert.Empty(_points.Store);
    }

    [Fact]
    public async Task ABadgeRule_GivesItsBadgeAsARuleGrant()
    {
        var rule = Rule(Teacher, threshold: 1, RewardKind.Badge, value: 0, badge: Lotus);

        await Attend(Teacher, RuleMade.AddDays(1), Student);

        var grant = Assert.Single(_grants.Store);
        Assert.Equal(rule.Id, grant.RuleId);
        Assert.Equal(Lotus.Name, grant.BadgeName);
        Assert.Equal(Student, grant.Subject);
    }

    [Fact]
    public async Task ATeachersRule_CountsOnlyVisitsToThatTeachersClasses()
    {
        Rule(Teacher, threshold: 2);

        await Attend(OtherTeacher, RuleMade.AddDays(1), Student);
        await Attend(Teacher, RuleMade.AddDays(2), Student);

        Assert.Empty(_points.Store);
    }

    [Fact]
    public async Task APresenceCorrectedAway_VoidsTheVisit_TheReturnReinstatesIt_AndWhatWasGivenStays()
    {
        Rule(Studio, threshold: 1);
        var occurrence = Guid.NewGuid();
        await AttendClass(Studio, occurrence, RuleMade.AddDays(1), Anna, Bohdan);

        await AttendClass(Studio, occurrence, RuleMade.AddDays(1), Bohdan);

        Assert.True(_visits.Store.Single(v => v.Subject == Anna).IsVoided);
        Assert.False(_visits.Store.Single(v => v.Subject == Bohdan).IsVoided);
        Assert.Contains(_points.Store, p => p.Subject == Anna);

        await AttendClass(Studio, occurrence, RuleMade.AddDays(1), Anna, Bohdan);

        Assert.Equal(2, _visits.Store.Count);
        Assert.All(_visits.Store, v => Assert.False(v.IsVoided));
    }

    [Fact]
    public async Task AVoidedVisit_DoesNotCountTowardsARule()
    {
        Rule(Studio, threshold: 2);
        var first = Guid.NewGuid();
        await AttendClass(Studio, first, RuleMade.AddDays(1), Anna);
        await AttendClass(Studio, first, RuleMade.AddDays(1));

        await Attend(Studio, RuleMade.AddDays(2), Anna);

        Assert.Empty(_points.Store);
    }

    [Fact]
    public async Task AClassThatChangedOwner_MovesItsVisitsToTheNewOwner_AndKeepsOneVisitPerSubject()
    {
        var occurrence = Guid.NewGuid();
        await AttendClass(Teacher, occurrence, RuleMade.AddDays(1), Student);

        await AttendClass(OtherTeacher, occurrence, RuleMade.AddDays(1), Student);

        var visit = Assert.Single(_visits.Store);
        Assert.Equal(OtherTeacher, visit.Owner);
        Assert.False(visit.IsVoided);
    }

    [Fact]
    public async Task AStudentOfTheWrongShapeForTheOwner_IsAWiringMistake_AndIsRefusedBeforeAnythingIsWritten()
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Attend(Teacher, RuleMade, Anna));

        Assert.Equal("gamification.subject_tenant_mismatch", refused.Message);
        Assert.Empty(_visits.Store);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
