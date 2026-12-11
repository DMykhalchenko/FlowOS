// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

public sealed class TeacherMembershipPlanUpdateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 11);

    [Fact]
    public void UpdateDetails_ChangesTheOfferAndRaisesAnEventOfTheTeacher()
    {
        var teacher = PlatformActorId.New();
        var plan = TeacherMembershipPlan.Create(teacher, "Базовий", 4, false, 30, 80000, Now);

        plan.UpdateDetails(" Місячний ", 0, true, 30, 220000, PlanScope.Group | PlanScope.Online, Now);

        Assert.Equal("Місячний", plan.Name);
        Assert.True(plan.IsUnlimited);
        Assert.Equal(0, plan.VisitCount);
        Assert.Equal(220000, plan.PriceKopecks);
        Assert.Equal(PlanScope.Group | PlanScope.Online, plan.Scope);
        var updated = Assert.Single(plan.DomainEvents.OfType<TeacherMembershipPlanUpdated>());
        Assert.Equal(teacher, updated.TeacherId);
        Assert.Equal(plan.Id, updated.PlanId);
    }

    [Fact]
    public void UpdateDetails_RefusesTheTermsCreateRefuses()
    {
        var plan = TeacherMembershipPlan.Create(PlatformActorId.New(), "Базовий", 4, false, 30, 80000, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => plan.UpdateDetails("Базовий", 4, false, 30, 0, PlanScopes.Default, Now));

        Assert.Equal("membership.plan_price_invalid", ex.Message);
        Assert.Equal(80000, plan.PriceKopecks);
    }

    [Fact]
    public void UpdateDetails_NeverReachesAnAbonementAlreadySold()
    {
        var plan = TeacherMembershipPlan.Create(PlatformActorId.New(), "Базовий", 4, false, 30, 80000, Now);
        var sold = plan.Sell(PlatformActorId.New(), Today, Now);

        plan.UpdateDetails("Стандарт", 8, false, 60, 140000, PlanScopes.Default, Now);

        Assert.Equal("Базовий", sold.PlanName);
        Assert.Equal(4, sold.RemainingVisits);
    }
}
