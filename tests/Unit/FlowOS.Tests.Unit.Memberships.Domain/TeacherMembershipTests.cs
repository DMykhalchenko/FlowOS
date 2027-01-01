// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

public sealed class TeacherMembershipTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 18);

    private static TeacherMembership Sold(PlatformActorId teacher, int visits = 2)
    {
        var plan = TeacherMembershipPlan.Create(teacher, "Пакет 4", visits, false, 30, 80000, Now);
        return plan.Sell(PlatformActorId.New(), Today, Now);
    }

    // #14053 — «came» taken off a closed class gives the visit back, once.
    [Fact]
    public void ReturnVisit_GivesTheVisitBackOnce()
    {
        var teacher = PlatformActorId.New();
        var membership = Sold(teacher);
        var attendance = Guid.NewGuid();
        membership.TryRedeemVisit(attendance, teacher, Today, Now);

        Assert.True(membership.ReturnVisit(attendance, Now));
        Assert.False(membership.ReturnVisit(attendance, Now));
        Assert.Equal(2, membership.RemainingVisits);
        Assert.Single(membership.DomainEvents.OfType<TeacherMembershipVisitReturned>());
        Assert.True(membership.TryRedeemVisit(attendance, teacher, Today, Now));
    }

    [Fact]
    public void Create_RaisesEventCarryingTheTeacher()
    {
        var teacher = PlatformActorId.New();
        var plan = TeacherMembershipPlan.Create(teacher, " Пакет 4 ", 4, false, 30, 80000, Now);

        Assert.Equal(teacher, plan.ActorId);
        Assert.Equal("Пакет 4", plan.Name);
        var created = Assert.Single(plan.DomainEvents.OfType<TeacherMembershipPlanCreated>());
        Assert.Equal(teacher, created.TeacherId);
    }

    [Fact]
    public void Create_RefusesTheSameTermsAStudiosPlanRefuses()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => TeacherMembershipPlan.Create(PlatformActorId.New(), "x", 0, false, 30, 80000, Now));
        Assert.Equal("membership.plan_visits_invalid", ex.Message);
    }

    [Fact]
    public void Sell_CopiesTermsAndOwnerAndNeverThePrice()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var plan = TeacherMembershipPlan.Create(teacher, "Пакет 4", 4, false, 30, 80000, Now);

        var membership = plan.Sell(student, Today, Now);

        Assert.Equal(teacher, membership.ActorId);
        Assert.Equal(student, membership.StudentId);
        Assert.Equal(4, membership.RemainingVisits);
        Assert.Equal(Today.AddDays(29), DateOnly.FromDateTime(membership.ValidUntil.UtcDateTime));
        Assert.Single(membership.DomainEvents.OfType<TeacherMembershipSold>());
    }

    [Fact]
    public void Sell_RefusesAWithdrawnPlan()
    {
        var plan = TeacherMembershipPlan.Create(PlatformActorId.New(), "Пакет", 4, false, 30, 80000, Now);
        plan.Deactivate();

        var ex = Assert.Throws<InvalidOperationException>(() => plan.Sell(PlatformActorId.New(), Today, Now));
        Assert.Equal("membership.plan_not_offered", ex.Message);
    }

    [Fact]
    public void TryRedeemVisit_OnTheOwnersClass_TakesOneVisit()
    {
        var teacher = PlatformActorId.New();
        var membership = Sold(teacher);

        Assert.True(membership.TryRedeemVisit(Guid.NewGuid(), teacher, Today, Now));
        Assert.Equal(1, membership.RemainingVisits);
    }

    [Fact]
    public void TryRedeemVisit_OnAnotherOwnersClass_IsRefused()
    {
        var membership = Sold(PlatformActorId.New());

        var ex = Assert.Throws<InvalidOperationException>(
            () => membership.TryRedeemVisit(Guid.NewGuid(), PlatformActorId.New(), Today, Now));
        Assert.Equal("membership.teacher_package_other_owner", ex.Message);
        Assert.Equal(2, membership.RemainingVisits);
    }

    [Fact]
    public void TryRedeemVisit_IsIdempotentOnRepeat()
    {
        var teacher = PlatformActorId.New();
        var membership = Sold(teacher);
        var attendance = Guid.NewGuid();

        Assert.True(membership.TryRedeemVisit(attendance, teacher, Today, Now));
        Assert.False(membership.TryRedeemVisit(attendance, teacher, Today, Now));
        Assert.Equal(1, membership.RemainingVisits);
    }

    [Fact]
    public void TryRedeemVisit_WhenSpent_IsRefused()
    {
        var teacher = PlatformActorId.New();
        var membership = Sold(teacher, visits: 1);
        membership.TryRedeemVisit(Guid.NewGuid(), teacher, Today, Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => membership.TryRedeemVisit(Guid.NewGuid(), teacher, Today, Now));
        Assert.Equal("membership.visits_exhausted", ex.Message);
    }

    [Fact]
    public void TryRedeemVisit_AfterTheTerm_IsRefused()
    {
        var teacher = PlatformActorId.New();
        var membership = Sold(teacher);

        var ex = Assert.Throws<InvalidOperationException>(
            () => membership.TryRedeemVisit(Guid.NewGuid(), teacher, Today.AddDays(31), Now));
        Assert.Equal("membership.expired", ex.Message);
    }
}
