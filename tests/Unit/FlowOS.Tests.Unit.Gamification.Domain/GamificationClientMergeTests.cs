using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// #7486 / DEC-277 item 5 — the host merged two clients: a Client-kind row follows its person onto the survivor, and only that (ADR-0019: an actor sharing the Guid is not a client).
public sealed class GamificationClientMergeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid Retired = Guid.NewGuid();
    private static readonly Guid Survivor = Guid.NewGuid();

    [Fact]
    public void AClientsAchievementPointsAndGrant_MoveToTheSurvivor_WithTheirSourcesUntouched()
    {
        var subject = GamificationSubject.OfClient(Retired);
        var achievement = Achievement.Create(Tenant, subject, AchievementType.FirstAttendance);
        achievement.Unlock("occurrence:1", Now);
        var points = PointTransaction.Award(Tenant, subject, 10, "learning:e1:step:1", "step", Now);
        var grant = RewardGrant.Grant(Tenant, subject, RewardId.New(), 5, "grant:1", Now);

        Assert.True(achievement.MoveClientOnMerge(Retired, Survivor));
        Assert.True(points.MoveClientOnMerge(Retired, Survivor));
        Assert.True(grant.MoveClientOnMerge(Retired, Survivor));

        var expected = GamificationSubject.OfClient(Survivor);
        Assert.Equal(expected, achievement.Subject);
        Assert.Equal(expected, points.Subject);
        Assert.Equal(expected, grant.Subject);
        Assert.True(achievement.IsUnlocked);
        Assert.Equal("learning:e1:step:1", points.Source);
        Assert.Equal("grant:1", grant.Source);
        Assert.Equal(Tenant, points.TenantId);
    }

    [Fact]
    public void AVisitMoves_AndItsKeyFollowsTheSubject()
    {
        var owner = RewardOwner.Studio(Tenant);
        var occurrence = Guid.NewGuid();
        var visit = AttendedVisit.Record(owner, GamificationSubject.OfClient(Retired), occurrence, Now, Now);

        Assert.True(visit.MoveClientOnMerge(Retired, Survivor));

        Assert.Equal(GamificationSubject.OfClient(Survivor), visit.Subject);
        Assert.Equal(AttendedVisit.SourceOf(occurrence, GamificationSubject.OfClient(Survivor)), visit.Source);
    }

    [Fact]
    public void AnActorWhoseGuidIsTheRetiredClients_AndAnotherClient_AreNotMoved()
    {
        var actor = GamificationSubject.OfActor(PlatformActorId.From(Retired));
        var bystander = GamificationSubject.OfClient(Guid.NewGuid());
        var actorPoints = PointTransaction.Award(null, actor, 10, "s", "r", Now);
        var otherPoints = PointTransaction.Award(Tenant, bystander, 10, "s", "r", Now);

        Assert.False(actorPoints.MoveClientOnMerge(Retired, Survivor));
        Assert.False(otherPoints.MoveClientOnMerge(Retired, Survivor));

        Assert.Equal(actor, actorPoints.Subject);
        Assert.Equal(bystander, otherPoints.Subject);
    }
}
