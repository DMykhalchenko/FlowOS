using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// #7335 (DEC-403, DEC-247) — one person's «Навчання» read: one personal streak over every subject that is them, and the badges earned
// (as given) and not earned (the active badge rules of their places). Nobody else's rows, no ranking.
public sealed class AchievementsOverviewTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 13, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly RewardOwner Studio = RewardOwner.Studio(Tenant);
    private static readonly RewardOwner Teacher = RewardOwner.Practitioner(PlatformActorId.New());
    private static readonly RewardOwner StrangersStudio = RewardOwner.Studio(TenantId.New());
    private static readonly PlatformActorId Me = PlatformActorId.New();
    private static readonly GamificationSubject AsActor = GamificationSubject.OfActor(Me);
    private static readonly GamificationSubject AsClient = GamificationSubject.OfClient(Guid.NewGuid());
    private static readonly GamificationSubject SomeoneElse = GamificationSubject.OfClient(Guid.NewGuid());

    private readonly InMemoryAttendedVisitRepository _visits = new();
    private readonly InMemoryRewardGrantRepository _grants = new();
    private readonly InMemoryRewardRuleRepository _rules = new();

    private Task<AchievementsOverviewDto> Read(params RewardOwner[] places) =>
        new GetAchievementsOverviewQueryHandler(_visits, _grants, _rules, new TestStreakZone(), new FixedTime(Now))
            .HandleAsync(new GetAchievementsOverviewQuery(Me, [AsClient.Id], places), CancellationToken.None);

    private void Visit(RewardOwner owner, GamificationSubject subject, int weeksAgo) =>
        _visits.Store.Add(AttendedVisit.Record(owner, subject, Guid.NewGuid(), Now.AddDays(-7 * weeksAgo), Now));

    private RewardRule BadgeRule(RewardOwner owner, string name)
    {
        var rule = RewardRule.Create(owner, RewardTrigger.Attendances, 5, RewardKind.Badge, 0, BadgeSpec.Create(name, "attendance", null), Now.AddDays(-60));
        _rules.Store.Add(rule);
        return rule;
    }

    [Fact]
    public async Task APersonWithNoVisits_HasNoStreakToShow()
    {
        var overview = await Read();

        Assert.False(overview.HasVisits);
        Assert.Equal(0, overview.StreakWeeks);
        Assert.Empty(overview.Badges);
    }

    [Fact]
    public async Task TheStreak_IsOnePersonalNumber_OverEverySubjectThatIsThem_AndNeverAnotherPersons()
    {
        Visit(Studio, AsClient, weeksAgo: 0);
        Visit(Teacher, AsActor, weeksAgo: 1);
        Visit(Studio, AsClient, weeksAgo: 2);
        Visit(Studio, SomeoneElse, weeksAgo: 3);

        var overview = await Read();

        Assert.True(overview.HasVisits);
        Assert.Equal(3, overview.StreakWeeks);
        Assert.Equal(3, overview.LastWeeks.Sum());
    }

    [Fact]
    public async Task Badges_AreEarnedAsGiven_ThenNotEarnedFromThePlacesAndTheClassesAttended_AndAStrangersRulesAreNotListed()
    {
        var earnedRule = BadgeRule(Studio, "Перші 5");
        var notYet = BadgeRule(Studio, "Десять");
        var teachersRule = BadgeRule(Teacher, "Віньяса");
        BadgeRule(StrangersStudio, "Чужий");
        Visit(Teacher, AsActor, weeksAgo: 1);
        _grants.Store.Add(RewardGrant.GrantBadgeFromRule(Tenant, AsClient, earnedRule.Id, earnedRule.Badge!.Value, $"attendances@{earnedRule.Id.Value}", Now.AddDays(-3)));
        earnedRule.Update(5, 0, BadgeSpec.Create("Перейменовано", "crown", null), Now);

        var overview = await Read(Studio);

        var earned = Assert.Single(overview.Badges, b => b.Earned);
        Assert.Equal((earnedRule.Id.Value, "Перші 5", "attendance"), (earned.RuleId, earned.Name, earned.IconKey));
        Assert.Equal(Now.AddDays(-3), earned.EarnedAt);
        Assert.Equal(
            new[] { notYet.Id.Value, teachersRule.Id.Value }.OrderBy(x => x),
            overview.Badges.Where(b => !b.Earned).Select(b => b.RuleId).OrderBy(x => x));
    }

    [Fact]
    public async Task AnEarnedBadge_StaysWhenItsRuleIsSwitchedOff_AndASwitchedOffRuleIsNotOfferedAsNotEarned()
    {
        var kept = BadgeRule(Studio, "Збережений");
        var off = BadgeRule(Studio, "Вимкнений");
        _grants.Store.Add(RewardGrant.GrantBadgeFromRule(Tenant, AsClient, kept.Id, kept.Badge!.Value, "x", Now.AddDays(-1)));
        kept.Deactivate(Now);
        off.Deactivate(Now);

        var overview = await Read(Studio);

        Assert.Equal(kept.Id.Value, Assert.Single(overview.Badges).RuleId);
    }
}
