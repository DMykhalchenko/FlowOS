using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// #7397, DEC-248 items 1–3 (D20-R1…R7) — the owner's rule «за що → що». Every typed error of the aggregate has a case here, and
// every case asserts the KEY, so a rule refused for the wrong reason does not pass.
public sealed class RewardRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly RewardOwner Studio = RewardOwner.Studio(Tenant);
    private static readonly RewardOwner Teacher = RewardOwner.Practitioner(PlatformActorId.New());
    private static readonly BadgeSpec Lotus = BadgeSpec.Create("Lotus", "achievement", null);

    private static RewardRule Points(RewardOwner? owner = null, int value = 25) =>
        RewardRule.Create(owner ?? Studio, RewardTrigger.PlanCompleted, 1, RewardKind.Points, value, null, Now);

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void AStudiosRule_IsOwnedByTheStudio_AndCarriesItsTenant()
    {
        var rule = Points(Studio);

        Assert.Equal(Studio, rule.Owner);
        Assert.Equal(Tenant, rule.TenantId);
        Assert.True(rule.IsActive);
        var created = Assert.IsType<RewardRuleCreated>(Assert.Single(rule.DomainEvents));
        Assert.Equal(rule.Id, created.RuleId);
        Assert.Equal(Tenant, created.TenantId);
    }

    [Fact]
    public void ATeachersRule_HasNoTenant()
    {
        var rule = Points(Teacher);

        Assert.Equal(Teacher, rule.Owner);
        Assert.Null(rule.TenantId);
    }

    [Fact]
    public void AnUnownedRule_IsRefused()
    {
        Assert.Equal("gamification.rule_owner_required", KeyOf(() =>
            RewardRule.Create(default, RewardTrigger.PlanCompleted, 1, RewardKind.Points, 5, null, Now)));
    }

    [Theory]
    [InlineData(RewardTrigger.Enrolled)]
    [InlineData(RewardTrigger.StepCompleted)]
    [InlineData((RewardTrigger)99)]
    public void ATriggerAnOwnerCannotChoose_IsNotAllowed(RewardTrigger trigger)
    {
        Assert.Equal("gamification.rule_trigger_not_allowed", KeyOf(() =>
            RewardRule.Create(Studio, trigger, 1, RewardKind.Points, 5, null, Now)));
    }

    // #7335 — with the streak evaluated, every trigger an owner may choose is available.
    [Theory]
    [InlineData(RewardTrigger.PlanCompleted)]
    [InlineData(RewardTrigger.Attendances)]
    [InlineData(RewardTrigger.StreakWeeks)]
    public void EveryTriggerAnOwnerMayChoose_IsAvailable(RewardTrigger trigger)
    {
        Assert.True(RewardRule.IsOwnerSelectable(trigger));
        Assert.True(RewardRule.IsAvailable(trigger));
    }

    [Fact]
    public void AStreakRule_IsCreated_ForAnyCountOfWeeksOfAtLeastOne()
    {
        var rule = RewardRule.Create(Teacher, RewardTrigger.StreakWeeks, 4, RewardKind.Badge, 0, Lotus, Now);

        Assert.Equal(4, rule.Threshold);
        Assert.Equal("gamification.rule_threshold_invalid", KeyOf(() =>
            RewardRule.Create(Teacher, RewardTrigger.StreakWeeks, 0, RewardKind.Badge, 0, Lotus, Now)));
    }

    // #7398 — the attended-visit ledger counts attendances, so an owner may now make a rule on them, with any count of at least one.
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public void AnAttendancesRule_IsAvailable_ForAnyCountOfAtLeastOne(int threshold)
    {
        var rule = RewardRule.Create(Teacher, RewardTrigger.Attendances, threshold, RewardKind.Badge, 0, Lotus, Now);

        Assert.Equal(RewardTrigger.Attendances, rule.Trigger);
        Assert.Equal(threshold, rule.Threshold);
    }

    [Fact]
    public void AnAttendancesRule_OfNoVisits_IsRefused()
    {
        Assert.Equal("gamification.rule_threshold_invalid", KeyOf(() =>
            RewardRule.Create(Studio, RewardTrigger.Attendances, 0, RewardKind.Points, 5, null, Now)));
    }

    [Theory]
    [InlineData(RewardKind.Points)]
    [InlineData(RewardKind.Badge)]
    [InlineData(RewardKind.FreeClass)]
    [InlineData(RewardKind.Discount)]
    public void AStudio_MayGiveEveryKind(RewardKind kind)
    {
        Assert.Contains(kind, RewardRule.AllowedKinds(RewardOwnerKind.Studio));
    }

    [Fact]
    public void ATeacherWithNoStudio_MayGiveOnlyPointsAndBadges_UntilMembershipsAndPaymentsCanName_ThemAsASubject()
    {
        Assert.Equal([RewardKind.Points, RewardKind.Badge], RewardRule.AllowedKinds(RewardOwnerKind.Practitioner));
    }

    [Theory]
    [InlineData(RewardKind.FreeClass, 1)]
    [InlineData(RewardKind.Discount, 10)]
    [InlineData((RewardKind)99, 1)]
    public void ATeacher_CannotCreateAKindOutsideTheirTable(RewardKind kind, int value)
    {
        Assert.Equal("gamification.rule_reward_kind_not_allowed_for_owner", KeyOf(() =>
            RewardRule.Create(Teacher, RewardTrigger.PlanCompleted, 1, kind, value, null, Now)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    public void APlanIsCompletedOnce_SoItsThresholdIsOne(int threshold)
    {
        Assert.Equal("gamification.rule_threshold_invalid", KeyOf(() =>
            RewardRule.Create(Studio, RewardTrigger.PlanCompleted, threshold, RewardKind.Points, 5, null, Now)));
    }

    [Theory]
    [InlineData(RewardKind.Points, 0)]
    [InlineData(RewardKind.Points, -5)]
    [InlineData(RewardKind.FreeClass, 0)]
    [InlineData(RewardKind.Discount, 0)]
    [InlineData(RewardKind.Discount, 101)]
    public void AValueOutsideTheKindsRange_IsRefused(RewardKind kind, int value)
    {
        Assert.Equal(kind == RewardKind.Discount ? "gamification.rule_percent_invalid" : "gamification.rule_value_invalid", KeyOf(() =>
            RewardRule.Create(Studio, RewardTrigger.PlanCompleted, 1, kind, value, null, Now)));
    }

    [Fact]
    public void ABadgeTakesNoValue()
    {
        Assert.Equal("gamification.rule_value_invalid", KeyOf(() =>
            RewardRule.Create(Studio, RewardTrigger.PlanCompleted, 1, RewardKind.Badge, 3, Lotus, Now)));
    }

    [Fact]
    public void ABadgeRule_NeedsItsBadge_AndNothingElseMayCarryOne()
    {
        Assert.Equal("gamification.rule_badge_required", KeyOf(() =>
            RewardRule.Create(Studio, RewardTrigger.PlanCompleted, 1, RewardKind.Badge, 0, null, Now)));
        Assert.Equal("gamification.rule_badge_not_allowed", KeyOf(() =>
            RewardRule.Create(Studio, RewardTrigger.PlanCompleted, 1, RewardKind.Points, 5, Lotus, Now)));
    }

    [Fact]
    public void ABadge_IsDataOfTheRule_NotAnEnumValue()
    {
        var rule = RewardRule.Create(Teacher, RewardTrigger.PlanCompleted, 1, RewardKind.Badge, 0,
            BadgeSpec.Create("  Ранковий лотос ", "milestone-step", " за перший план "), Now);

        var badge = rule.Badge!.Value;
        Assert.Equal("Ранковий лотос", badge.Name);
        Assert.Equal("milestone-step", badge.IconKey);
        Assert.Equal("за перший план", badge.Description);
    }

    [Theory]
    [InlineData("", "achievement", "gamification.badge_name_invalid")]
    [InlineData("   ", "achievement", "gamification.badge_name_invalid")]
    public void ABadgeNeedsAName(string name, string icon, string key)
    {
        Assert.Equal(key, KeyOf(() => BadgeSpec.Create(name, icon, null)));
    }

    // DEC-369 addendum (owner, 2026-10-19): the icon is one of twelve glyphs `FlowIcon` already draws.
    [Theory]
    [InlineData("achievement")]
    [InlineData("reward")]
    [InlineData("crown")]
    [InlineData("milestone-step")]
    [InlineData("trust")]
    [InlineData("recurring")]
    [InlineData("attendance")]
    [InlineData("visit")]
    [InlineData("discipline-tag")]
    [InlineData("calendar")]
    [InlineData("moon")]
    [InlineData("gamification")]
    public void EveryIconOfTheFixedSet_IsAccepted(string icon)
    {
        Assert.Equal(icon, BadgeSpec.Create("x", icon, null).IconKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("lotus")]          // a well-formed key that is not in the set
    [InlineData("Achievement")]    // the set is case-sensitive
    [InlineData("lo tus")]
    [InlineData("achievement ;")]
    public void AnIconOutsideTheSet_IsRefused(string icon)
    {
        Assert.Equal("gamification.badge_icon_invalid", KeyOf(() => BadgeSpec.Create("x", icon, null)));
    }

    [Fact]
    public void TheSet_HasTwelveDistinctKeys_AndEachFitsTheColumn()
    {
        Assert.Equal(12, BadgeSpec.IconKeys.Count);
        Assert.Equal(12, BadgeSpec.IconKeys.Distinct(StringComparer.Ordinal).Count());
        Assert.All(BadgeSpec.IconKeys, k => Assert.InRange(k.Length, 1, BadgeSpec.MaxIconKey));
    }

    [Fact]
    public void ABadgeHasLengthLimits()
    {
        Assert.Equal("gamification.badge_name_invalid", KeyOf(() => BadgeSpec.Create(new string('a', BadgeSpec.MaxName + 1), "achievement", null)));
        Assert.Equal("gamification.badge_icon_invalid", KeyOf(() => BadgeSpec.Create("x", new string('a', BadgeSpec.MaxIconKey + 1), null)));
        Assert.Equal("gamification.badge_description_too_long", KeyOf(() => BadgeSpec.Create("x", "achievement", new string('a', BadgeSpec.MaxDescription + 1))));
    }

    [Fact]
    public void Update_ChangesTheValue_AndRaisesOne_Event()
    {
        var rule = Points(value: 25);
        rule.ClearDomainEvents();

        rule.Update(1, 40, null, Now.AddHours(1));

        Assert.Equal(40, rule.Value);
        Assert.Equal(Now.AddHours(1), rule.UpdatedAt);
        Assert.IsType<RewardRuleUpdated>(Assert.Single(rule.DomainEvents));
    }

    [Fact]
    public void Update_ChecksTheSameShapeAsCreate_AndAnInvalidOneChangesNothing()
    {
        var rule = Points(value: 25);
        rule.ClearDomainEvents();

        Assert.Equal("gamification.rule_value_invalid", KeyOf(() => rule.Update(1, 0, null, Now)));
        Assert.Equal("gamification.rule_badge_not_allowed", KeyOf(() => rule.Update(1, 30, Lotus, Now)));
        Assert.Equal("gamification.rule_threshold_invalid", KeyOf(() => rule.Update(2, 30, null, Now)));

        Assert.Equal(25, rule.Value);
        Assert.Empty(rule.DomainEvents);
    }

    [Fact]
    public void ABadgeRule_CanChangeItsBadge_ButNotDropIt()
    {
        var rule = RewardRule.Create(Studio, RewardTrigger.PlanCompleted, 1, RewardKind.Badge, 0, Lotus, Now);

        rule.Update(1, 0, BadgeSpec.Create("Sun", "moon", "d"), Now);

        Assert.Equal("Sun", rule.Badge!.Value.Name);
        Assert.Equal("gamification.rule_badge_required", KeyOf(() => rule.Update(1, 0, null, Now)));
    }

    [Fact]
    public void TheTriggerAndTheKind_CannotBeChanged_ByAnyCaller()
    {
        // Structural, not behavioural: the setters are private, so no caller — a handler, a test, a later slice — can re-point a
        // rule that awards are already keyed by. To change one, deactivate the rule and create another.
        foreach (var name in new[] { nameof(RewardRule.Trigger), nameof(RewardRule.Kind), nameof(RewardRule.OwnerKind), nameof(RewardRule.OwnerId) })
            Assert.False(typeof(RewardRule).GetProperty(name)!.SetMethod!.IsPublic, name);
    }

    [Fact]
    public void Deactivate_SwitchesTheRuleOff_Once()
    {
        var rule = Points();
        rule.ClearDomainEvents();

        rule.Deactivate(Now.AddHours(1));
        rule.Deactivate(Now.AddHours(2));

        Assert.False(rule.IsActive);
        Assert.Equal(Now.AddHours(1), rule.UpdatedAt);
        Assert.IsType<RewardRuleDeactivated>(Assert.Single(rule.DomainEvents));
    }

    [Fact]
    public void ADeactivatedRule_CannotBeEdited()
    {
        var rule = Points();
        rule.Deactivate(Now);

        Assert.Equal("gamification.rule_not_active", KeyOf(() => rule.Update(1, 30, null, Now)));
    }

    [Fact]
    public void AccountMerge_MovesATeachersRule_ButNeverAStudiosThatSharesTheGuid()
    {
        var retired = PlatformActorId.New();
        var survivor = PlatformActorId.New();
        var teachers = Points(RewardOwner.Practitioner(retired));
        // A tenant whose Guid equals the retired actor's: a different owner entirely (ADR-0019).
        var studios = Points(new RewardOwner(RewardOwnerKind.Studio, retired.Value));

        Assert.True(teachers.MoveOwnerOnMerge(retired, survivor));
        Assert.False(studios.MoveOwnerOnMerge(retired, survivor));

        Assert.Equal(RewardOwner.Practitioner(survivor), teachers.Owner);
        Assert.Equal(retired.Value, studios.OwnerId);
    }
}
