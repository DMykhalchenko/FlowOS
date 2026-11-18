// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// DEC-419 (#10848) — a first-visit plan: the term starts at the first consumed visit, no later than N days after purchase.
// The membership is issued with the widest window it could end with; the first visit pulls the end in; no job fixes the
// "no visit by day N" case because the stored window already is the final one.
public sealed class MembershipFirstVisitTermTests
{
    private static readonly DateOnly Purchase = new(2026, 11, 2);
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);

    private static MembershipPurchase PurchaseOf(int termDays, int? within)
    {
        var plan = MembershipPlan.Create(TenantId.New(), "Базовий", 4, false, termDays, 190000, firstVisitStartWithinDays: within);
        return MembershipPurchase.Request(plan, MembershipClientId.New(), Now);
    }

    private static Membership Issue(int termDays = 30, int within = 7, int? pause = null)
    {
        var (from, until, latest) = PurchaseOf(termDays, within).TermWindowFrom(Purchase);
        return Membership.Create(TenantId.New(), MembershipClientId.New(), "Базовий", 4, from, until,
            pauseDaysAllowed: pause, termStartLatestOn: latest);
    }

    private static DateOnly Day(DateTimeOffset d) => DateOnly.FromDateTime(d.UtcDateTime);

    [Fact]
    public void Plan_CarriesTheStartAndRefusesOutOfRange()
    {
        var plan = MembershipPlan.Create(TenantId.New(), "Базовий", 4, false, 30, 190000, firstVisitStartWithinDays: 7);
        Assert.Equal(7, plan.FirstVisitStartWithinDays);
        Assert.Equal(7, Assert.Single(plan.DomainEvents.OfType<MembershipPlanCreated>()).FirstVisitStartWithinDays);

        foreach (var bad in new[] { 0, -1, 61 })
        {
            var ex = Assert.Throws<InvalidOperationException>(
                () => MembershipPlan.Create(TenantId.New(), "x", 4, false, 30, 190000, firstVisitStartWithinDays: bad));
            Assert.Equal("membership.plan_first_visit_start_invalid", ex.Message);
        }
    }

    [Fact]
    public void SetFirstVisitStart_ChangesItOnce_AndUpdateDetailsLeavesItAlone()
    {
        var plan = MembershipPlan.Create(TenantId.New(), "Базовий", 4, false, 30, 190000);
        plan.ClearDomainEvents();

        plan.SetFirstVisitStart(7, Now);
        plan.SetFirstVisitStart(7, Now);
        plan.UpdateDetails("Базовий", 4, false, 30, 200000, PlanScopes.Default);

        Assert.Equal(7, plan.FirstVisitStartWithinDays);
        Assert.Single(plan.DomainEvents.OfType<MembershipPlanUpdated>(), e => e.FirstVisitStartWithinDays == 7 && e.PriceKopecks == 190000);
    }

    [Fact]
    public void WithoutTheMode_TheWindowIsTheOldOne()
    {
        var (from, until, latest) = PurchaseOf(30, within: null).TermWindowFrom(Purchase);

        Assert.Equal(Purchase, Day(from));
        Assert.Equal(Purchase.AddDays(29), Day(until));
        Assert.Null(latest);
    }

    [Fact]
    public void WithTheMode_TheWindowIsTheWidestPossibleAndTheLatestStartIsNDaysOut()
    {
        var (from, until, latest) = PurchaseOf(30, within: 7).TermWindowFrom(Purchase);

        Assert.Equal(Purchase, Day(from));
        Assert.Equal(Purchase.AddDays(7 + 29), Day(until));
        Assert.Equal(Purchase.AddDays(7), latest);
    }

    [Fact]
    public void PurchaseSnapshotsTheMode_ALaterPlanEditDoesNotChangeIt()
    {
        var plan = MembershipPlan.Create(TenantId.New(), "Базовий", 4, false, 30, 190000, firstVisitStartWithinDays: 7);
        var purchase = MembershipPurchase.Request(plan, MembershipClientId.New(), Now);

        plan.SetFirstVisitStart(null, Now);

        Assert.Equal(7, purchase.FirstVisitStartWithinDays);
    }

    [Fact]
    public void FirstVisitBeforeTheLatestDay_StartsTheTermThatDay()
    {
        var m = Issue();

        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Purchase.AddDays(3), Now);

        Assert.Equal(Purchase.AddDays(3), m.ValidFromDate);
        Assert.Equal(Purchase.AddDays(3 + 29), m.ValidUntilDate);
        Assert.False(m.IsTermOpen);
        Assert.Single(m.DomainEvents.OfType<MembershipTermFixed>());
    }

    [Fact]
    public void FirstVisitOnTheLatestDay_KeepsTheWidestWindow()
    {
        var m = Issue();
        var until = m.ValidUntilDate;

        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Purchase.AddDays(7), Now);

        Assert.Equal(until, m.ValidUntilDate);
        Assert.Equal(Purchase.AddDays(7), m.ValidFromDate);
    }

    [Fact]
    public void FirstVisitAfterTheLatestDay_FindsTheTermAlreadyFixedByTheCalendar()
    {
        var m = Issue();
        var from = m.ValidFromDate;
        var until = m.ValidUntilDate;

        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Purchase.AddDays(10), Now);

        Assert.Equal(from, m.ValidFromDate);
        Assert.Equal(until, m.ValidUntilDate);
        Assert.False(m.IsTermOpen);
        Assert.DoesNotContain(m.DomainEvents, e => e is MembershipTermFixed);
    }

    [Fact]
    public void NeverVisited_TheStoredWindowIsTheFinalOne()
    {
        var m = Issue();

        Assert.True(m.IsValidOn(Purchase.AddDays(7 + 29)));
        Assert.False(m.IsValidOn(Purchase.AddDays(7 + 30)));
    }

    [Fact]
    public void ASecondVisit_DoesNotMoveTheWindowAgain()
    {
        var m = Issue();
        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Purchase.AddDays(2), Now);
        var until = m.ValidUntilDate;

        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Purchase.AddDays(5), Now);

        Assert.Equal(until, m.ValidUntilDate);
        Assert.Single(m.DomainEvents.OfType<MembershipTermFixed>());
    }

    [Fact]
    public void APauseBeforeTheFirstVisit_KeepsItsExtensionWhenTheTermIsFixed()
    {
        var m = Issue(pause: 7);
        m.Suspend("holiday", Purchase.AddDays(1));
        m.Resume(Now.AddDays(3), Purchase.AddDays(3));
        var extendedUntil = m.ValidUntilDate;
        Assert.Equal(Purchase.AddDays(7 + 29 + 2), extendedUntil);

        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Purchase.AddDays(4), Now);

        Assert.Equal(Purchase.AddDays(4), m.ValidFromDate);
        Assert.Equal(Purchase.AddDays(4 + 29 + 2), m.ValidUntilDate);
    }

    [Fact]
    public void AnAdminEditingTheWindow_ClosesTheOpenTerm()
    {
        var m = Issue();

        m.UpdateDetails("Базовий", 4, false, Now, Now.AddDays(40));

        Assert.False(m.IsTermOpen);
    }

    [Fact]
    public void AMembershipWithoutTheMode_IsNeverOpen_AndAVisitChangesNoWindow()
    {
        var (from, until, latest) = PurchaseOf(30, within: null).TermWindowFrom(Purchase);
        var m = Membership.Create(TenantId.New(), MembershipClientId.New(), "Базовий", 4, from, until, termStartLatestOn: latest);

        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Purchase.AddDays(3), Now);

        Assert.False(m.IsTermOpen);
        Assert.Equal(Purchase, m.ValidFromDate);
        Assert.DoesNotContain(m.DomainEvents, e => e is MembershipTermFixed);
    }
}
