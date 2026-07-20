using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

public sealed class MembershipTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MembershipClientId Client = MembershipClientId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset Future = Now.AddMonths(1);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    private static Membership Active(int visits = 5) =>
        Membership.Create(Tenant, Client, "Monthly", visits, Now.AddDays(-1), Future);

    // ── Create ───────────────────────────────────────────────────────────

    [Fact]
    public void Create_ValidInput_EmitsMembershipActivated()
    {
        var m = Active();
        var evt = Assert.Single(m.DomainEvents.OfType<MembershipActivated>());
        Assert.Equal(5, evt.InitialVisits);
        Assert.Equal("Monthly", evt.PlanName);
    }

    [Fact]
    public void Create_ZeroVisits_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Membership.Create(Tenant, Client, "Plan", 0, Now, Future));
    }

    [Fact]
    public void Create_InvalidPeriod_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Membership.Create(Tenant, Client, "Plan", 5, Future, Now));
    }

    // ── TryConsumeVisit ──────────────────────────────────────────────────

    [Fact]
    public void TryConsumeVisit_DecrementsBalance_EmitsVisitConsumed()
    {
        var m = Active(visits: 3);
        var attendanceId = Guid.NewGuid();

        var result = m.TryConsumeVisit(attendanceId, Guid.NewGuid(), Today, Now);

        Assert.True(result);
        Assert.Equal(2, m.RemainingVisits);
        var evt = Assert.Single(m.DomainEvents.OfType<VisitConsumed>());
        Assert.Equal(2, evt.RemainingVisitsAfter);
        Assert.Equal(attendanceId, evt.AttendanceId);
    }

    [Fact]
    public void TryConsumeVisit_SameAttendance_IsIdempotent()
    {
        var m = Active();
        var attendanceId = Guid.NewGuid();

        m.TryConsumeVisit(attendanceId, Guid.NewGuid(), Today, Now);
        var result = m.TryConsumeVisit(attendanceId, Guid.NewGuid(), Today, Now);

        Assert.False(result);
        Assert.Equal(4, m.RemainingVisits);
    }

    [Fact]
    public void TryConsumeVisit_Exhausted_Throws()
    {
        var m = Active(visits: 1);
        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now);

        Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));
    }

    [Fact]
    public void TryConsumeVisit_Expired_Throws()
    {
        var m = Membership.Create(Tenant, Client, "Old", 5, Now.AddDays(-10), Now.AddDays(-1));

        Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));
    }

    [Fact]
    public void TryConsumeVisit_Suspended_Throws()
    {
        var m = Active();
        m.Suspend("admin_action");

        Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));
    }

    // ── Unlimited ────────────────────────────────────────────────────────

    private static Membership Unlimited() =>
        Membership.Create(Tenant, Client, "Unlimited", 0, Now.AddDays(-1), Future, isUnlimited: true);

    [Fact]
    public void Create_Unlimited_IgnoresVisitCount_SetsFlagAndZeroBalance()
    {
        var m = Unlimited();

        Assert.True(m.IsUnlimited);
        Assert.Equal(0, m.RemainingVisits);
        var evt = Assert.Single(m.DomainEvents.OfType<MembershipActivated>());
        Assert.Equal(0, evt.InitialVisits);
    }

    [Fact]
    public void TryConsumeVisit_Unlimited_AllowsRepeatedConsumption_WithoutDecrementing()
    {
        var m = Unlimited();

        for (var i = 0; i < 25; i++)
            Assert.True(m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));

        Assert.Equal(0, m.RemainingVisits);
        Assert.Equal(25, m.DomainEvents.OfType<VisitConsumed>().Count());
        Assert.All(m.DomainEvents.OfType<VisitConsumed>(), e => Assert.Equal(0, e.RemainingVisitsAfter));
    }

    [Fact]
    public void TryConsumeVisit_Unlimited_PastValidUntil_Throws()
    {
        var m = Membership.Create(Tenant, Client, "Unlimited", 0, Now.AddDays(-10), Now.AddDays(-1), isUnlimited: true);

        Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));
    }

    [Fact]
    public void TryConsumeVisit_Unlimited_Suspended_Throws()
    {
        var m = Unlimited();
        m.Suspend("admin_action");

        Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));
    }

    [Fact]
    public void IsValidOn_Unlimited_ZeroBalance_ReturnsTrue()
    {
        Assert.True(Unlimited().IsValidOn(Today));
    }

    // ── Suspend ──────────────────────────────────────────────────────────

    [Fact]
    public void Suspend_ActiveMembership_EmitsMembershipSuspended()
    {
        var m = Active();
        m.Suspend("payment_failed");

        Assert.Equal(MembershipStatus.Suspended, m.Status);
        var evt = Assert.Single(m.DomainEvents.OfType<MembershipSuspended>());
        Assert.Equal("payment_failed", evt.ReasonCode);
    }

    [Fact]
    public void Suspend_AlreadySuspended_IsIdempotent()
    {
        var m = Active();
        m.Suspend("reason");
        m.Suspend("reason_again");

        Assert.Single(m.DomainEvents.OfType<MembershipSuspended>());
    }

    [Fact]
    public void Suspend_ExpiredMembership_Throws()
    {
        var m = Active();
        m.MarkExpired(Now);

        Assert.Throws<InvalidOperationException>(() => m.Suspend("reason"));
    }

    // ── UpdateDetails (#1414) ────────────────────────────────────────────

    [Fact]
    public void UpdateDetails_ChangesEditableFields()
    {
        var m = Active(visits: 5);
        var from = Now.AddDays(1);
        var until = Now.AddMonths(2);
        m.UpdateDetails("Quarterly", 20, isUnlimited: false, from, until);

        Assert.Equal("Quarterly", m.PlanName);
        Assert.Equal(20, m.RemainingVisits);
        Assert.False(m.IsUnlimited);
        Assert.Equal(from, m.ValidFrom);
        Assert.Equal(until, m.ValidUntil);
    }

    [Fact]
    public void UpdateDetails_ToUnlimited_ZeroesVisitBalance()
    {
        var m = Active(visits: 5);
        m.UpdateDetails("Unlimited", 99, isUnlimited: true, Now, Future);

        Assert.True(m.IsUnlimited);
        Assert.Equal(0, m.RemainingVisits);
    }

    [Fact]
    public void UpdateDetails_TrimsPlanName()
    {
        var m = Active();
        m.UpdateDetails("  Monthly  ", 5, isUnlimited: false, Now, Future);
        Assert.Equal("Monthly", m.PlanName);
    }

    [Fact]
    public void UpdateDetails_EmptyPlanName_Throws()
    {
        var m = Active();
        Assert.Throws<ArgumentException>(() => m.UpdateDetails("  ", 5, false, Now, Future));
    }

    [Fact]
    public void UpdateDetails_ZeroVisitsForCountBased_Throws()
    {
        var m = Active();
        var ex = Assert.Throws<InvalidOperationException>(() => m.UpdateDetails("Plan", 0, false, Now, Future));
        Assert.Equal("membership.visits_invalid", ex.Message);
    }

    [Fact]
    public void UpdateDetails_InvalidValidityWindow_Throws()
    {
        var m = Active();
        var ex = Assert.Throws<InvalidOperationException>(() => m.UpdateDetails("Plan", 5, false, Future, Now));
        Assert.Equal("membership.invalid_validity_period", ex.Message);
    }

    [Fact]
    public void UpdateDetails_ExpiredMembership_Throws()
    {
        var m = Active();
        m.MarkExpired(Now);
        var ex = Assert.Throws<InvalidOperationException>(() => m.UpdateDetails("Plan", 5, false, Now, Future));
        Assert.Equal("membership.already_expired", ex.Message);
    }

    [Fact]
    public void UpdateDetails_SuspendedMembership_IsAllowed()
    {
        var m = Active();
        m.Suspend("reason");
        m.UpdateDetails("Corrected", 8, isUnlimited: false, Now, Future);

        Assert.Equal("Corrected", m.PlanName);
        Assert.Equal(MembershipStatus.Suspended, m.Status);
    }

    // ── MarkExpired ──────────────────────────────────────────────────────

    [Fact]
    public void MarkExpired_Active_EmitsMembershipExpired()
    {
        var m = Active();
        m.MarkExpired(Now);

        Assert.Equal(MembershipStatus.Expired, m.Status);
        Assert.Single(m.DomainEvents.OfType<MembershipExpired>());
    }

    [Fact]
    public void MarkExpired_AlreadyExpired_IsIdempotent()
    {
        var m = Active();
        m.MarkExpired(Now);
        m.MarkExpired(Now);

        Assert.Single(m.DomainEvents.OfType<MembershipExpired>());
    }

    // ── IsValidOn ────────────────────────────────────────────────────────

    [Fact]
    public void IsValidOn_ActiveWithBalance_ReturnsTrue()
    {
        Assert.True(Active().IsValidOn(Today));
    }

    [Fact]
    public void IsValidOn_AfterExpiry_ReturnsFalse()
    {
        var m = Membership.Create(Tenant, Client, "Plan", 5, Now.AddDays(-10), Now.AddDays(-1));
        Assert.False(m.IsValidOn(Today));
    }

    [Fact]
    public void IsValidOn_ZeroBalance_ReturnsFalse()
    {
        var m = Active(visits: 1);
        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now);
        Assert.False(m.IsValidOn(Today));
    }

    // ── #3066 — boundaries are DATES, not moments ────────────────────────
    //
    // The defect: the admin form stores «until 20 August» as 2026-08-20T00:00Z, and the old instant
    // comparison (`now <= ValidUntil`) made it invalid from 00:00 ON the 20th — the customer lost the
    // final day they had paid for. These pin the boundary at both ends of the last day, because a fix
    // that merely moved the cliff a few hours would still satisfy a test that only checked the morning.

    private static readonly DateOnly LastDay = new(2026, 8, 20);

    private static Membership SoldUntil20August(int visits = 5) =>
        Membership.Create(
            Tenant, Client, "Monthly", visits,
            new DateTimeOffset(2026, 7, 20, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 8, 20, 0, 0, 0, TimeSpan.Zero));

    [Fact]
    public void IsValidOn_LastDay_IsStillValid()
    {
        Assert.True(SoldUntil20August().IsValidOn(LastDay));
    }

    [Fact]
    public void IsValidOn_DayAfterLastDay_IsExpired()
    {
        Assert.False(SoldUntil20August().IsValidOn(LastDay.AddDays(1)));
    }

    [Fact]
    public void IsValidOn_FirstDay_IsValid()
    {
        Assert.True(SoldUntil20August().IsValidOn(new DateOnly(2026, 7, 20)));
    }

    [Fact]
    public void IsValidOn_DayBeforeFirstDay_IsNotYetValid()
    {
        Assert.False(SoldUntil20August().IsValidOn(new DateOnly(2026, 7, 19)));
    }

    [Fact]
    public void TryConsumeVisit_OnLastDay_Succeeds()
    {
        var m = SoldUntil20August(visits: 3);

        Assert.True(m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), LastDay, Now));
        Assert.Equal(2, m.RemainingVisits);
    }

    [Fact]
    public void TryConsumeVisit_DayAfterLastDay_Throws()
    {
        var m = SoldUntil20August();

        Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), LastDay.AddDays(1), Now));
    }

    // A one-day pass. The instant comparison rejected this outright (both ends land on the same midnight,
    // so `validUntil <= validFrom` held), which made a drop-in day pass unrepresentable rather than merely
    // unsold — and it is the shape most likely to expose an off-by-one-day boundary.
    [Fact]
    public void Create_SameDayWindow_IsValidOnThatDay()
    {
        var day = new DateTimeOffset(2026, 8, 20, 0, 0, 0, TimeSpan.Zero);
        var m = Membership.Create(Tenant, Client, "Day pass", 1, day, day);

        Assert.True(m.IsValidOn(LastDay));
        Assert.False(m.IsValidOn(LastDay.AddDays(1)));
        Assert.False(m.IsValidOn(LastDay.AddDays(-1)));
    }

    [Fact]
    public void Create_EndDateBeforeStartDate_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Membership.Create(
            Tenant, Client, "Backwards", 5,
            new DateTimeOffset(2026, 8, 20, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 8, 19, 0, 0, 0, TimeSpan.Zero)));
    }
}
