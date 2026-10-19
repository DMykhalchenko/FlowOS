using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// DEC-154 items 1–2 and DEC-248 item 4: a subject is a client (a tenant is present) or a platform actor
// (no tenant); a reward's tenant comes from its owner.
public sealed class GamificationSubjectTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void ClientAndActor_SharingOneGuid_AreDifferentSubjects()
    {
        var shared = Guid.NewGuid();

        var client = GamificationSubject.OfClient(shared);
        var actor = GamificationSubject.OfActor(PlatformActorId.From(shared));

        Assert.NotEqual(client, actor);
        Assert.Equal(client.Id, actor.Id);
    }

    [Fact]
    public void Achievement_OfClient_NeedsATenant()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Achievement.Create(null, GamificationSubject.OfClient(Guid.NewGuid()), AchievementType.FirstBooking));

        Assert.Equal("gamification.subject_tenant_mismatch", ex.Message);
    }

    [Fact]
    public void Achievement_OfActor_RefusesATenant()
    {
        var actor = GamificationSubject.OfActor(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(
            () => Achievement.Create(Tenant, actor, AchievementType.FirstBooking));

        Assert.Equal("gamification.subject_tenant_mismatch", ex.Message);
    }

    [Fact]
    public void Achievement_OfActor_WithNoTenant_RaisesAnEventWithNoTenant()
    {
        var actor = GamificationSubject.OfActor(PlatformActorId.New());

        var a = Achievement.Create(null, actor, AchievementType.FirstAttendance);
        a.Unlock("occurrence:1", Now);

        Assert.Null(a.TenantId);
        Assert.Equal(GamificationSubjectKind.PlatformActor, a.SubjectKind);
        var unlocked = Assert.IsType<AchievementUnlocked>(Assert.Single(a.DomainEvents));
        Assert.Null(unlocked.TenantId);
        Assert.Equal(actor, unlocked.Subject);
    }

    [Fact]
    public void Achievement_OfClient_RaisesAnEventCarryingTheTenant()
    {
        var client = GamificationSubject.OfClient(Guid.NewGuid());

        var a = Achievement.Create(Tenant, client, AchievementType.FirstBooking);
        a.Unlock("booking:1", Now);

        var unlocked = Assert.IsType<AchievementUnlocked>(Assert.Single(a.DomainEvents));
        Assert.Equal(Tenant, unlocked.TenantId);
        Assert.Equal(client, unlocked.Subject);
    }

    [Fact]
    public void AnUnsetSubject_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Achievement.Create(Tenant, default, AchievementType.FirstBooking));

        Assert.Equal("gamification.subject_required", ex.Message);
    }

    [Fact]
    public void PointTransaction_HoldsTheSamePairing_ForAwardAndSpend()
    {
        var client = GamificationSubject.OfClient(Guid.NewGuid());
        var actor = GamificationSubject.OfActor(PlatformActorId.New());

        Assert.Equal("gamification.subject_tenant_mismatch",
            Assert.Throws<InvalidOperationException>(() => PointTransaction.Award(null, client, 10, "s", "r", Now)).Message);
        Assert.Equal("gamification.subject_tenant_mismatch",
            Assert.Throws<InvalidOperationException>(() => PointTransaction.Award(Tenant, actor, 10, "s", "r", Now)).Message);
        Assert.Equal("gamification.subject_tenant_mismatch",
            Assert.Throws<InvalidOperationException>(() => PointTransaction.Spend(Tenant, actor, 10, "s", "r", Now)).Message);
    }

    [Fact]
    public void PointTransaction_OfActor_AwardRaisesAnEventWithNoTenant()
    {
        var actor = GamificationSubject.OfActor(PlatformActorId.New());

        var tx = PointTransaction.Award(null, actor, 10, "step:1", "r", Now);

        Assert.Null(tx.TenantId);
        var awarded = Assert.IsType<PointsAwarded>(Assert.Single(tx.DomainEvents));
        Assert.Null(awarded.TenantId);
        Assert.Equal(actor, awarded.Subject);
    }

    [Fact]
    public void RewardGrant_HoldsTheSamePairing()
    {
        var client = GamificationSubject.OfClient(Guid.NewGuid());
        var actor = GamificationSubject.OfActor(PlatformActorId.New());
        var reward = RewardId.New();

        Assert.Equal("gamification.subject_tenant_mismatch",
            Assert.Throws<InvalidOperationException>(() => RewardGrant.Grant(null, client, reward, 0, "s", Now)).Message);
        Assert.Equal("gamification.subject_tenant_mismatch",
            Assert.Throws<InvalidOperationException>(() => RewardGrant.Grant(Tenant, actor, reward, 0, "s", Now)).Message);

        var grant = RewardGrant.Grant(null, actor, reward, 0, "badge:1", Now);
        Assert.Null(grant.TenantId);
        Assert.Equal(actor, grant.Subject);
    }

    [Fact]
    public void Reward_OfStudio_TakesItsTenantFromTheOwner()
    {
        var reward = Reward.Create(RewardOwner.Studio(Tenant), "Free class", 100);

        Assert.Equal(Tenant, reward.TenantId);
        Assert.Equal(RewardOwnerKind.Studio, reward.OwnerKind);
        Assert.Equal(Tenant.Value, reward.OwnerId);
    }

    [Fact]
    public void Reward_OfPractitioner_HasNoTenant()
    {
        var teacher = PlatformActorId.New();

        var reward = Reward.Create(RewardOwner.Practitioner(teacher), "Badge", 0);

        Assert.Null(reward.TenantId);
        Assert.Equal(RewardOwnerKind.Practitioner, reward.OwnerKind);
        Assert.Equal(teacher.Value, reward.OwnerId);
    }

    [Fact]
    public void Reward_WithNoOwner_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Reward.Create(default, "Badge", 0));

        Assert.Equal("gamification.reward_owner_required", ex.Message);
    }
}
