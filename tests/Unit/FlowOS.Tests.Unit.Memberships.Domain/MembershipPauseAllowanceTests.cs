// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// DEC-418 (#10847) — a plan's pause allowance is copied onto the membership; a pause that ends moves the term by the days
// actually paused, capped at what is left; a membership with no rule behaves exactly as before.
public sealed class MembershipPauseAllowanceTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);

    private static DateOnly Day(int offset) => DateOnly.FromDateTime(Start.AddDays(offset).UtcDateTime);

    private static Membership NewMembership(int? allowance) =>
        Membership.Create(TenantId.New(), MembershipClientId.New(), "Базовий", 8,
            Start, Start.AddDays(29), pauseDaysAllowed: allowance);

    [Fact]
    public void Plan_CarriesTheAllowanceAndRaisesItInTheEvent()
    {
        var plan = MembershipPlan.Create(TenantId.New(), "Базовий", 4, false, 30, 190000, pauseDaysAllowed: 7);

        Assert.Equal(7, plan.PauseDaysAllowed);
        Assert.Equal(7, Assert.Single(plan.DomainEvents.OfType<MembershipPlanCreated>()).PauseDaysAllowed);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(366)]
    public void Plan_RefusesAnAllowanceOutOfRange(int days)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => MembershipPlan.Create(TenantId.New(), "x", 4, false, 30, 190000, pauseDaysAllowed: days));
        Assert.Equal("membership.plan_pause_invalid", ex.Message);
    }

    [Fact]
    public void SetPauseAllowance_ChangesItOnceAndNotWhenUnchanged()
    {
        var plan = MembershipPlan.Create(TenantId.New(), "Базовий", 4, false, 30, 190000);
        plan.ClearDomainEvents();

        plan.SetPauseAllowance(10, Start);
        plan.SetPauseAllowance(10, Start);

        Assert.Equal(10, plan.PauseDaysAllowed);
        Assert.Single(plan.DomainEvents.OfType<MembershipPlanUpdated>());
    }

    [Fact]
    public void UpdateDetails_LeavesAConfiguredAllowanceAlone()
    {
        var plan = MembershipPlan.Create(TenantId.New(), "Базовий", 4, false, 30, 190000, pauseDaysAllowed: 7);

        plan.UpdateDetails("Базовий", 4, false, 30, 200000, PlanScopes.Default);

        Assert.Equal(7, plan.PauseDaysAllowed);
    }

    [Fact]
    public void Purchase_SnapshotsTheAllowance()
    {
        var plan = MembershipPlan.Create(TenantId.New(), "Базовий", 4, false, 30, 190000, pauseDaysAllowed: 7);

        var purchase = MembershipPurchase.Request(plan, MembershipClientId.New(), Start);
        plan.SetPauseAllowance(14, Start);

        Assert.Equal(7, purchase.PauseDaysAllowed);
    }

    [Fact]
    public void Resume_ExtendsTheTermByTheDaysPaused()
    {
        var m = NewMembership(allowance: 7);
        var until = m.ValidUntil;

        m.Suspend("holiday", Day(5));
        m.Resume(Start.AddDays(8), Day(8));

        Assert.Equal(until.AddDays(3), m.ValidUntil);
        Assert.Equal(3, m.PauseDaysUsed);
        Assert.Equal(4, m.PauseDaysRemaining);
        Assert.Null(m.PausedSince);
        Assert.Equal(3, m.DomainEvents.OfType<MembershipResumed>().Single().PauseDaysGranted);
        Assert.Single(m.DomainEvents.OfType<MembershipExtended>());
    }

    [Fact]
    public void Resume_AfterALongerPause_GivesBackOnlyTheRemainingAllowance()
    {
        var m = NewMembership(allowance: 7);
        var until = m.ValidUntil;

        m.Suspend("holiday", Day(2));
        m.Resume(Start.AddDays(22), Day(22));

        Assert.Equal(until.AddDays(7), m.ValidUntil);
        Assert.Equal(7, m.PauseDaysUsed);
        Assert.Equal(0, m.PauseDaysRemaining);
    }

    [Fact]
    public void Suspend_WithTheAllowanceUsedUp_IsRefused()
    {
        var m = NewMembership(allowance: 7);
        m.Suspend("holiday", Day(2));
        m.Resume(Start.AddDays(9), Day(9));

        var ex = Assert.Throws<InvalidOperationException>(() => m.Suspend("again", Day(12)));

        Assert.Equal("membership.pause_not_allowed", ex.Message);
        Assert.Equal(MembershipStatus.Active, m.Status);
    }

    [Fact]
    public void Suspend_OnAPlanThatSellsNoPause_IsRefused()
    {
        var m = NewMembership(allowance: 0);

        var ex = Assert.Throws<InvalidOperationException>(() => m.Suspend("holiday", Day(2)));

        Assert.Equal("membership.pause_not_allowed", ex.Message);
    }

    [Fact]
    public void Resume_TwiceInARow_GrantsOnce()
    {
        var m = NewMembership(allowance: 7);
        m.Suspend("holiday", Day(2));
        m.Resume(Start.AddDays(5), Day(5));
        var until = m.ValidUntil;

        m.Resume(Start.AddDays(6), Day(6));

        Assert.Equal(until, m.ValidUntil);
        Assert.Equal(3, m.PauseDaysUsed);
    }

    [Fact]
    public void Resume_OnSameDay_GrantsNothing()
    {
        var m = NewMembership(allowance: 7);
        var until = m.ValidUntil;
        m.Suspend("holiday", Day(2));

        m.Resume(Start.AddDays(2).AddHours(3), Day(2));

        Assert.Equal(until, m.ValidUntil);
        Assert.Equal(0, m.PauseDaysUsed);
        Assert.DoesNotContain(m.DomainEvents, e => e is MembershipExtended);
    }

    [Fact]
    public void WithoutARule_ThePauseIsUnlimitedAndDoesNotMoveTheTerm()
    {
        var m = NewMembership(allowance: null);
        var until = m.ValidUntil;

        m.Suspend("holiday");
        m.Resume(Start.AddDays(40), Day(40));

        Assert.Equal(until, m.ValidUntil);
        Assert.Equal(0, m.PauseDaysUsed);
        Assert.Null(m.PauseDaysRemaining);
    }

    [Fact]
    public void Suspend_WithARuleAndNoClock_IsAProgrammingError()
    {
        var m = NewMembership(allowance: 7);

        Assert.Throws<ArgumentNullException>(() => m.Suspend("holiday"));
    }

    [Fact]
    public void Resume_CountsTheStudiosDaysNotUtcDates()
    {
        var m = NewMembership(allowance: 7);
        var until = m.ValidUntil;
        // 22:30 UTC on 5 Nov is already 6 Nov in Kyiv; 22:30 UTC on 7 Nov is 8 Nov there. The studio's pause is three days
        // (6 -> 9 would be wrong, 6 -> 8 is two), and UTC dates would say two as well only by accident: pass the studio's days.
        m.Suspend("holiday", new DateOnly(2026, 11, 6), new DateTimeOffset(2026, 11, 5, 22, 30, 0, TimeSpan.Zero));
        m.Resume(new DateTimeOffset(2026, 11, 7, 22, 30, 0, TimeSpan.Zero), new DateOnly(2026, 11, 8));

        Assert.Equal(until.AddDays(2), m.ValidUntil);
        Assert.Equal(2, m.PauseDaysUsed);
    }

    [Fact]
    public void Suspend_AfterTheLastValidDay_IsRefused()
    {
        var m = NewMembership(allowance: 7);

        var ex = Assert.Throws<InvalidOperationException>(() => m.Suspend("late", Day(40)));

        Assert.Equal("membership.expired", ex.Message);
        Assert.Equal(MembershipStatus.Active, m.Status);
    }

    [Fact]
    public void Resume_OfAPausedMembershipWithARuleAndNoStudioDay_IsAProgrammingError()
    {
        var m = NewMembership(allowance: 7);
        m.Suspend("holiday", Day(2));

        Assert.Throws<ArgumentNullException>(() => m.Resume(Start.AddDays(5)));
    }
}
