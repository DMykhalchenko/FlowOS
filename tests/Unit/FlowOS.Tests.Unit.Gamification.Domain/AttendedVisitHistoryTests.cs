using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// #10291 (DEC-404 item 1) — the replay of a past class records its visits and nothing else, adds only what the class lacks, and a
// rule created after launch never counts what the replay recorded.
public sealed class AttendedVisitHistoryTests
{
    private static readonly DateTimeOffset Launch = new(2026, 11, 13, 9, 0, 0, TimeSpan.Zero);
    private static readonly RewardOwner Studio = RewardOwner.Studio(TenantId.New());
    private static readonly GamificationSubject Anna = GamificationSubject.OfClient(Guid.NewGuid());
    private static readonly GamificationSubject Bohdan = GamificationSubject.OfClient(Guid.NewGuid());

    private readonly InMemoryAttendedVisitRepository _visits = new();
    private readonly InMemoryRewardRuleRepository _rules = new();
    private readonly InMemoryPointTransactionRepository _points = new();
    private readonly InMemoryRewardGrantRepository _grants = new();
    private readonly InMemoryAchievementRepository _achievements = new();

    private Task<int> Replay(Guid occurrence, DateTimeOffset heldAt, params GamificationSubject[] present) =>
        new RecordAttendedVisitHistoryHandler(_visits, new FixedTime(Launch))
            .HandleAsync(new RecordAttendedVisitHistoryCommand(Studio, occurrence, heldAt, present), CancellationToken.None);

    [Fact]
    public async Task APastClass_GetsItsVisits_AndNothingIsGranted()
    {
        _rules.Store.Add(RewardRule.Create(Studio, RewardTrigger.Attendances, 1, RewardKind.Points, 10, null, Launch.AddDays(-90)));

        var added = await Replay(Guid.NewGuid(), Launch.AddDays(-30), Anna, Bohdan);

        Assert.Equal(2, added);
        Assert.Equal(2, _visits.Store.Count);
        Assert.Empty(_points.Store);
        Assert.Empty(_grants.Store);
        Assert.Empty(_achievements.Store);
    }

    [Fact]
    public async Task AReRun_AddsNothing_AndAVisitTheLivePathVoided_StaysVoided()
    {
        var occurrence = Guid.NewGuid();
        var voided = AttendedVisit.Record(Studio, Anna, occurrence, Launch.AddDays(-2), Launch.AddDays(-2));
        voided.Void(Launch.AddDays(-1));
        _visits.Store.Add(voided);

        Assert.Equal(1, await Replay(occurrence, Launch.AddDays(-2), Anna, Bohdan));
        Assert.Equal(0, await Replay(occurrence, Launch.AddDays(-2), Anna, Bohdan));

        Assert.Equal(2, _visits.Store.Count);
        Assert.True(_visits.Store.Single(v => v.Subject == Anna).IsVoided);
    }

    // DEC-404 item 1 with DEC-403 item 3: a threshold the history crosses gives nothing — a rule made after launch counts from its creation.
    [Fact]
    public async Task ARuleMadeAfterLaunch_DoesNotCountTheReplayedVisits()
    {
        for (var i = 0; i < 5; i++)
            await Replay(Guid.NewGuid(), Launch.AddDays(-7 * (i + 1)), Anna);
        _rules.Store.Add(RewardRule.Create(Studio, RewardTrigger.Attendances, 3, RewardKind.Points, 40, null, Launch.AddHours(1)));

        await new ReconcileAttendedVisitsHandler(
                _visits,
                new OwnerRewardRuleSource(_rules, new DefaultRewardRuleSource()),
                new RuleRewardGiver(new AwardPointsHandler(_points), new GrantRuleBadgeHandler(_grants), new GrantRuleFreeClassHandler(_grants), new GrantRuleDiscountHandler(_grants)),
                new UnlockAchievementHandler(_achievements),
                new FixedTime(Launch.AddDays(1)),
                new TestStreakZone())
            .HandleAsync(new ReconcileAttendedVisitsCommand(Studio, Guid.NewGuid(), Launch.AddDays(1), [Anna]), CancellationToken.None);

        Assert.Empty(_points.Store);
        // The history does count for the achievements, at the first live visit: six visits — the first one is held, the tenth is not yet.
        Assert.Contains(_achievements.Store, a => a.Type == AchievementType.FirstAttendance && a.IsUnlocked);
        Assert.DoesNotContain(_achievements.Store, a => a.Type == AchievementType.TenAttendances);
    }
}
