using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// DEC-137 §4 — a merge moves a retired platform actor's rows to the survivor, and only theirs: every move matches the
// subject's Kind AND Id, because a CRM ClientId and a tenant may share the retired actor's Guid (ADR-0019).
public sealed class GamificationAccountMergeTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Retired = PlatformActorId.New();
    private static readonly PlatformActorId Survivor = PlatformActorId.New();

    [Fact]
    public void AnActorsAchievement_MovesToTheSurvivor_AndKeepsItsOtherFacts()
    {
        var a = Achievement.Create(null, GamificationSubject.OfActor(Retired), AchievementType.FirstAttendance);
        a.Unlock("occurrence:1", Now);

        Assert.True(a.MoveSubjectOnMerge(Retired, Survivor));

        Assert.Equal(GamificationSubject.OfActor(Survivor), a.Subject);
        Assert.Null(a.TenantId);
        Assert.True(a.IsUnlocked);
    }

    [Fact]
    public void AClientWhoseGuidIsTheRetiredActors_IsNotMoved()
    {
        var tenant = TenantId.New();
        var clientWithTheSameGuid = GamificationSubject.OfClient(Retired.Value);
        var a = Achievement.Create(tenant, clientWithTheSameGuid, AchievementType.FirstBooking);
        var tx = PointTransaction.Award(tenant, clientWithTheSameGuid, 10, "s", "r", Now);
        var grant = RewardGrant.Grant(tenant, clientWithTheSameGuid, RewardId.New(), 5, "g", Now);

        Assert.False(a.MoveSubjectOnMerge(Retired, Survivor));
        Assert.False(tx.MoveSubjectOnMerge(Retired, Survivor));
        Assert.False(grant.MoveSubjectOnMerge(Retired, Survivor));

        Assert.Equal(clientWithTheSameGuid, a.Subject);
        Assert.Equal(clientWithTheSameGuid, tx.Subject);
        Assert.Equal(clientWithTheSameGuid, grant.Subject);
    }

    [Fact]
    public void AnotherActorsRows_AreNotMoved()
    {
        var other = GamificationSubject.OfActor(PlatformActorId.New());
        var tx = PointTransaction.Award(null, other, 10, "s", "r", Now);

        Assert.False(tx.MoveSubjectOnMerge(Retired, Survivor));
        Assert.Equal(other, tx.Subject);
    }

    [Fact]
    public void ATeachersReward_MovesToTheSurvivor_AndStaysWithoutATenant()
    {
        var reward = Reward.Create(RewardOwner.Practitioner(Retired), "Badge", 0);

        Assert.True(reward.MoveOwnerOnMerge(Retired, Survivor));

        Assert.Equal(RewardOwner.Practitioner(Survivor), reward.Owner);
        Assert.Null(reward.TenantId);
    }

    [Fact]
    public void AStudiosReward_WhoseTenantIsTheRetiredActorsGuid_IsNotMoved()
    {
        var studio = RewardOwner.Studio(new TenantId(Retired.Value));
        var reward = Reward.Create(studio, "Free class", 100);

        Assert.False(reward.MoveOwnerOnMerge(Retired, Survivor));

        Assert.Equal(studio, reward.Owner);
    }
}
