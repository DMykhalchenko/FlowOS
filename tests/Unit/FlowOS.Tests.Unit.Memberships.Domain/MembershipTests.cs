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

        var result = m.TryConsumeVisit(attendanceId, Guid.NewGuid(), Now);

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

        m.TryConsumeVisit(attendanceId, Guid.NewGuid(), Now);
        var result = m.TryConsumeVisit(attendanceId, Guid.NewGuid(), Now);

        Assert.False(result);
        Assert.Equal(4, m.RemainingVisits);
    }

    [Fact]
    public void TryConsumeVisit_Exhausted_Throws()
    {
        var m = Active(visits: 1);
        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Now);

        Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Now));
    }

    [Fact]
    public void TryConsumeVisit_Expired_Throws()
    {
        var m = Membership.Create(Tenant, Client, "Old", 5, Now.AddDays(-10), Now.AddDays(-1));

        Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Now));
    }

    [Fact]
    public void TryConsumeVisit_Suspended_Throws()
    {
        var m = Active();
        m.Suspend("admin_action");

        Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Now));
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
            Assert.True(m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Now));

        Assert.Equal(0, m.RemainingVisits);
        Assert.Equal(25, m.DomainEvents.OfType<VisitConsumed>().Count());
        Assert.All(m.DomainEvents.OfType<VisitConsumed>(), e => Assert.Equal(0, e.RemainingVisitsAfter));
    }

    [Fact]
    public void TryConsumeVisit_Unlimited_PastValidUntil_Throws()
    {
        var m = Membership.Create(Tenant, Client, "Unlimited", 0, Now.AddDays(-10), Now.AddDays(-1), isUnlimited: true);

        Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Now));
    }

    [Fact]
    public void TryConsumeVisit_Unlimited_Suspended_Throws()
    {
        var m = Unlimited();
        m.Suspend("admin_action");

        Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Now));
    }

    [Fact]
    public void IsValidAt_Unlimited_ZeroBalance_ReturnsTrue()
    {
        Assert.True(Unlimited().IsValidAt(Now));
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

    // ── IsValidAt ────────────────────────────────────────────────────────

    [Fact]
    public void IsValidAt_ActiveWithBalance_ReturnsTrue()
    {
        Assert.True(Active().IsValidAt(Now));
    }

    [Fact]
    public void IsValidAt_AfterExpiry_ReturnsFalse()
    {
        var m = Membership.Create(Tenant, Client, "Plan", 5, Now.AddDays(-10), Now.AddDays(-1));
        Assert.False(m.IsValidAt(Now));
    }

    [Fact]
    public void IsValidAt_ZeroBalance_ReturnsFalse()
    {
        var m = Active(visits: 1);
        m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Now);
        Assert.False(m.IsValidAt(Now));
    }
}
