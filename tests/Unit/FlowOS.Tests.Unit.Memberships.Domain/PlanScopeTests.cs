// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

public sealed class PlanScopeTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(PlanScope.Group, PlanScope.Group, true)]
    [InlineData(PlanScope.Group, PlanScope.Individual, false)]
    [InlineData(PlanScope.Individual, PlanScope.Individual, true)]
    [InlineData(PlanScope.Group, PlanScope.EventsAndWorkshops, false)]
    [InlineData(PlanScope.EventsAndWorkshops, PlanScope.EventsAndWorkshops, true)]
    [InlineData(PlanScope.Group, PlanScope.Group | PlanScope.Online, true)]
    [InlineData(PlanScope.Online, PlanScope.Group | PlanScope.Online, true)]
    [InlineData(PlanScope.Individual, PlanScope.Group | PlanScope.Online, false)]
    [InlineData(PlanScope.Group | PlanScope.Individual, PlanScope.Individual | PlanScope.Online, true)]
    public void Covers_AnySharedArea(PlanScope held, PlanScope classAreas, bool expected) =>
        Assert.Equal(expected, PlanScopes.Covers(held, classAreas));

    [Fact]
    public void Offsite_IsStoredButNeverApplied()
    {
        var plan = MembershipPlan.Create(Tenant, "Retreats", 4, false, 30, 100_000, PlanScope.Group | PlanScope.Offsite);

        Assert.True(plan.Scope.HasFlag(PlanScope.Offsite));
        Assert.False(PlanScopes.Covers(plan.Scope, PlanScope.Offsite));
    }

    [Theory]
    [InlineData(PlanScope.None)]
    [InlineData(PlanScope.Offsite)]
    [InlineData((PlanScope)64)]
    public void Create_ScopeThatAppliesToNothing_IsRefused(PlanScope scope) =>
        Assert.Equal(
            "membership.plan_scope_invalid",
            Assert.Throws<InvalidOperationException>(() => MembershipPlan.Create(Tenant, "x", 4, false, 30, 100, scope)).Message);

    [Fact]
    public void Update_ScopeThatAppliesToNothing_IsRefused()
    {
        var plan = MembershipPlan.Create(Tenant, "x", 4, false, 30, 100);

        Assert.Equal(
            "membership.plan_scope_invalid",
            Assert.Throws<InvalidOperationException>(() => plan.UpdateDetails("x", 4, false, 30, 100, PlanScope.None)).Message);
    }

    [Fact]
    public void Default_IsGroupOnly_AndTheEventsCarryTheScope()
    {
        var plan = MembershipPlan.Create(Tenant, "x", 4, false, 30, 100);

        Assert.Equal(PlanScope.Group, plan.Scope);
        Assert.Equal(PlanScope.Group, Assert.Single(plan.DomainEvents.OfType<MembershipPlanCreated>()).Scope);
    }

    [Fact]
    public void ThePlansScopeIsSnapshottedOntoPurchaseAndMembership()
    {
        var scope = PlanScope.Group | PlanScope.Online | PlanScope.EventsAndWorkshops;
        var plan = MembershipPlan.Create(Tenant, "x", 4, false, 30, 100, scope);

        var purchase = MembershipPurchase.Request(plan, MembershipClientId.New(), Now);
        plan.UpdateDetails("x", 4, false, 30, 100, PlanScope.Individual);

        Assert.Equal(scope, purchase.Scope);
        var membership = Membership.Create(
            Tenant, MembershipClientId.New(), "x", 4, Now, Now.AddDays(30), scope: purchase.Scope);
        Assert.Equal(scope, membership.Scope);
        Assert.False(membership.CoversIndividualSessions);
    }

    [Fact]
    public void AMembershipWithoutAPlan_IsGroupOnly() =>
        Assert.Equal(
            PlanScope.Group,
            Membership.Create(Tenant, MembershipClientId.New(), "x", 4, Now, Now.AddDays(30)).Scope);

    [Fact]
    public void TheOrdinalsAreFixed()
    {
        Assert.Equal(1, (int)PlanScope.Group);
        Assert.Equal(2, (int)PlanScope.Individual);
        Assert.Equal(4, (int)PlanScope.Online);
        Assert.Equal(8, (int)PlanScope.EventsAndWorkshops);
        Assert.Equal(16, (int)PlanScope.Offsite);
    }
}
