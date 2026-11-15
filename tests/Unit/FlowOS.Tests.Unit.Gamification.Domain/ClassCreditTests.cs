using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// #7392 (D20-T9) — «Зараховано»: what ONE class gave the person. Only what changed; a class that changed nothing is an empty answer.
public sealed class ClassCreditTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 13, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly RewardOwner Studio = RewardOwner.Studio(Tenant);
    private static readonly PlatformActorId Me = PlatformActorId.New();
    private static readonly GamificationSubject AsClient = GamificationSubject.OfClient(Guid.NewGuid());

    private readonly InMemoryAttendedVisitRepository _visits = new();
    private readonly InMemoryRewardGrantRepository _grants = new();

    private Task<ClassCreditDto> Read(Guid occurrenceId) =>
        new GetClassCreditQueryHandler(_visits, _grants, new TestStreakZone(), new FixedTime(Now))
            .HandleAsync(new GetClassCreditQuery(Me, [AsClient.Id], occurrenceId), CancellationToken.None);

    private Guid Visit(int weeksAgo)
    {
        var occurrence = Guid.NewGuid();
        _visits.Store.Add(AttendedVisit.Record(Studio, AsClient, occurrence, Now.AddDays(-7 * weeksAgo), Now));
        return occurrence;
    }

    [Fact]
    public async Task AClassThatLengthenedTheStreak_ShowsTheStreak()
    {
        Visit(weeksAgo: 2);
        Visit(weeksAgo: 1);
        var today = Visit(weeksAgo: 0);

        var credit = await Read(today);

        Assert.Equal(3, credit.StreakWeeks);
        Assert.Empty(credit.Badges);
    }

    [Fact]
    public async Task ASecondClassInTheSameWeek_ChangesNoStreak_AndIsEmpty()
    {
        Visit(weeksAgo: 1);
        Visit(weeksAgo: 0);
        var second = Visit(weeksAgo: 0);

        Assert.True((await Read(second)).IsEmpty);
    }

    [Fact]
    public async Task AClassThePersonWasNotCreditedFor_GivesNothing()
    {
        Visit(weeksAgo: 1);

        Assert.True((await Read(Guid.NewGuid())).IsEmpty);
    }

    [Fact]
    public async Task ABadgeGivenForThisClass_IsShown_AndOneGivenForAnotherClassIsNot()
    {
        var rule = RewardRule.Create(Studio, RewardTrigger.Attendances, 5, RewardKind.Badge, 0, BadgeSpec.Create("П'ять візитів", "attendance", "Пʼять занять"), Now.AddDays(-60));
        var thisClass = Visit(weeksAgo: 0);
        var other = Visit(weeksAgo: 3);
        _grants.Store.Add(RewardGrant.GrantBadgeFromRule(Tenant, AsClient, rule.Id, rule.Badge!.Value, $"occurrence:{thisClass}:{AsClient.Id}@{rule.Id.Value}", Now));
        _grants.Store.Add(RewardGrant.GrantBadgeFromRule(Tenant, AsClient, rule.Id, rule.Badge!.Value, $"occurrence:{other}:{AsClient.Id}@{rule.Id.Value}", Now));

        var credit = await Read(thisClass);

        var badge = Assert.Single(credit.Badges);
        Assert.Equal("П'ять візитів", badge.Name);
    }
}
