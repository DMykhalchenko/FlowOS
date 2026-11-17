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
    private static readonly DateTimeOffset FixedFrom = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FixedUntil = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private const string PlanNameInvalid = "membership.plan_name_invalid";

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
    public void AUD_MEMB_004_Create_PlanNameLongerThanTheColumn_IsADomainError()
    {
        var tooLong = new string('x', Membership.PlanNameMaxLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            Membership.Create(Tenant, Client, tooLong, 5, FixedFrom, FixedUntil));
        Assert.Equal(PlanNameInvalid, ex.Message);
    }

    [Fact]
    public void AUD_MEMB_004_Create_BlankPlanName_IsADomainErrorWithAKey()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Membership.Create(Tenant, Client, "   ", 5, FixedFrom, FixedUntil));
        Assert.Equal(PlanNameInvalid, ex.Message);
    }

    [Fact]
    public void Create_PlanNameOfExactlyTheColumnLength_AfterTrim_IsAcceptedAndStoredTrimmed()
    {
        var name = new string('x', Membership.PlanNameMaxLength);

        var m = Membership.Create(Tenant, Client, $"  {name}  ", 5, FixedFrom, FixedUntil);

        Assert.Equal(name, m.PlanName);
        Assert.Equal(name, Assert.Single(m.DomainEvents.OfType<MembershipActivated>()).PlanName);
    }

    [Fact]
    public void Create_ZeroVisits_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Membership.Create(Tenant, Client, "Plan", 0, Now, Future));
        Assert.Equal("membership.visits_invalid", ex.Message);
    }

    [Fact]
    public void Create_InvalidPeriod_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Membership.Create(Tenant, Client, "Plan", 5, Future, Now));
        Assert.Equal("membership.invalid_validity_period", ex.Message);
    }

    // ── PurchasedAt (#3744) ──────────────────────────────────────────────

    [Fact]
    public void Create_RecordsPurchasedAtWhenSupplied()
    {
        var purchased = new DateTimeOffset(new DateTime(2026, 7, 1, 14, 30, 0), TimeSpan.Zero);
        var m = Membership.Create(Tenant, Client, "Plan", 5, Now, Future, purchasedAt: purchased);
        Assert.Equal(purchased, m.PurchasedAt);
    }

    [Fact]
    public void Create_DefaultsPurchasedAtToNow()
    {
        var before = DateTimeOffset.UtcNow;
        var m = Active();
        Assert.InRange(m.PurchasedAt, before, DateTimeOffset.UtcNow);
    }

    // PurchasedAt is a MOMENT, unlike the validity boundaries, which are day labels collapsed to midnight
    // (#3066/#3075). Normalising it would destroy the ordering it exists to provide.
    [Fact]
    public void Create_DoesNotNormalisePurchasedAtToADayBoundary()
    {
        var purchased = new DateTimeOffset(new DateTime(2026, 7, 1, 14, 30, 0), TimeSpan.Zero);
        var m = Membership.Create(Tenant, Client, "Plan", 5, Now, Future, purchasedAt: purchased);
        Assert.Equal(new TimeSpan(14, 30, 0), m.PurchasedAt.TimeOfDay);
    }

    [Fact]
    public void UpdateDetails_DoesNotChangePurchasedAt()
    {
        var purchased = new DateTimeOffset(new DateTime(2026, 7, 1), TimeSpan.Zero);
        var m = Membership.Create(Tenant, Client, "Plan", 5, Now, Future, purchasedAt: purchased);

        m.UpdateDetails("Renamed", 10, false, Now, Future);

        Assert.Equal(purchased, m.PurchasedAt);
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

        var ex = Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));
        Assert.Equal("membership.visits_exhausted", ex.Message);
    }

    [Fact]
    public void TryConsumeVisit_BeforeValidFrom_IsRefused()
    {
        var from = new DateTimeOffset(2030, 6, 10, 0, 0, 0, TimeSpan.Zero);
        var m = Membership.Create(Tenant, Client, "Plan", 5, from, from.AddMonths(1));
        var dayBefore = DateOnly.FromDateTime(from.UtcDateTime).AddDays(-1);

        Assert.False(m.IsValidOn(dayBefore));
        var ex = Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), dayBefore, from));
        Assert.Equal("membership.not_yet_valid", ex.Message);
        Assert.Equal(5, m.RemainingVisits);
        Assert.Empty(m.DomainEvents.OfType<VisitConsumed>());
    }

    [Fact]
    public void TryConsumeVisit_OnValidFromDay_IsAccepted()
    {
        var from = new DateTimeOffset(2030, 6, 10, 0, 0, 0, TimeSpan.Zero);
        var m = Membership.Create(Tenant, Client, "Plan", 5, from, from.AddMonths(1));

        Assert.True(m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), DateOnly.FromDateTime(from.UtcDateTime), from));
        Assert.Equal(4, m.RemainingVisits);
    }

    [Fact]
    public void TryConsumeVisit_Expired_Throws()
    {
        var m = Membership.Create(Tenant, Client, "Old", 5, Now.AddDays(-10), Now.AddDays(-1));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));
        Assert.Equal("membership.expired", ex.Message);
    }

    [Fact]
    public void TryConsumeVisit_Suspended_Throws()
    {
        var m = Active();
        m.Suspend("admin_action");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));
        Assert.Equal("membership.frozen", ex.Message);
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

        var ex = Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));
        Assert.Equal("membership.expired", ex.Message);
    }

    [Fact]
    public void TryConsumeVisit_Unlimited_Suspended_Throws()
    {
        var m = Unlimited();
        m.Suspend("admin_action");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now));
        Assert.Equal("membership.frozen", ex.Message);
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

    // ArgumentException today, like every other blank-string guard in this aggregate; whether these sites become
    // domain errors is AUD-MEMB-004's decision, and its fix changes this assertion with the rest.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Suspend_BlankReason_Throws_AndLeavesTheMembershipActive(string reason)
    {
        var m = Active();

        Assert.Throws<ArgumentException>(() => m.Suspend(reason));

        Assert.Equal(MembershipStatus.Active, m.Status);
        Assert.Empty(m.DomainEvents.OfType<MembershipSuspended>());
    }

    // ── Resume (#8676) — the transition table, one test per row, the exact key asserted ─────────────
    // Fixed instants throughout (TIME-003): the window is 2026-01-01 … 2026-02-01 and every clock is passed in.

    private const string Expired = "membership.expired";
    private const string Frozen = "membership.frozen";
    private static readonly DateTimeOffset ResumedAt = new(2026, 1, 20, 9, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly InWindow = new(2026, 1, 15);
    private static readonly DateOnly AfterWindow = new(2026, 2, 2);

    private static Membership Fixed(int visits = 5, bool isUnlimited = false) =>
        Membership.Create(Tenant, Client, "Monthly", visits, FixedFrom, FixedUntil, isUnlimited, purchasedAt: FixedFrom);

    private static Membership FixedSuspended(int visits = 5, bool isUnlimited = false)
    {
        var m = Fixed(visits, isUnlimited);
        m.Suspend("admin_action");
        return m;
    }

    [Fact]
    public void Table_ActiveSuspend_BecomesSuspended_RaisesMembershipSuspended()
    {
        var m = Fixed();

        m.Suspend("payment_failed");

        Assert.Equal(MembershipStatus.Suspended, m.Status);
        Assert.Equal("payment_failed", Assert.Single(m.DomainEvents.OfType<MembershipSuspended>()).ReasonCode);
    }

    [Fact]
    public void Table_SuspendedSuspend_IsANoOp()
    {
        var m = FixedSuspended();

        m.Suspend("again");

        Assert.Equal(MembershipStatus.Suspended, m.Status);
        Assert.Single(m.DomainEvents.OfType<MembershipSuspended>());
    }

    [Fact]
    public void Table_SuspendedResume_BecomesActive_RaisesMembershipResumed()
    {
        var m = FixedSuspended();

        m.Resume(ResumedAt);

        Assert.Equal(MembershipStatus.Active, m.Status);
        var evt = Assert.Single(m.DomainEvents.OfType<MembershipResumed>());
        Assert.Equal(Tenant, evt.TenantId);
        Assert.Equal(m.Id, evt.MembershipId);
        Assert.Equal(ResumedAt, evt.OccurredAt);
    }

    [Fact]
    public void Table_ActiveResume_IsANoOp()
    {
        var m = Fixed();

        m.Resume(ResumedAt);

        Assert.Equal(MembershipStatus.Active, m.Status);
        Assert.Empty(m.DomainEvents.OfType<MembershipResumed>());
    }

    [Fact]
    public void Table_ResumeTwice_RaisesOneEvent()
    {
        var m = FixedSuspended();

        m.Resume(ResumedAt);
        m.Resume(ResumedAt.AddHours(1));

        Assert.Equal(ResumedAt, Assert.Single(m.DomainEvents.OfType<MembershipResumed>()).OccurredAt);
    }

    [Fact]
    public void Table_SuspendedTryConsumeVisit_IsRefusedWithTheFrozenKey()
    {
        var m = FixedSuspended(visits: 3);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), InWindow, ResumedAt));

        Assert.Equal(Frozen, ex.Message);
        Assert.Equal(3, m.RemainingVisits);
        Assert.Empty(m.ConsumedVisits);
        Assert.Empty(m.DomainEvents.OfType<VisitConsumed>());
    }

    [Fact]
    public void Table_SuspendedUpdateDetails_IsAllowedAndStaysSuspended()
    {
        var m = FixedSuspended();

        m.UpdateDetails("Renamed", 9, isUnlimited: false, FixedFrom, FixedUntil);

        Assert.Equal(MembershipStatus.Suspended, m.Status);
        Assert.Equal("Renamed", m.PlanName);
        Assert.Equal(9, m.RemainingVisits);
    }

    [Fact]
    public void Table_SuspendedIsValidOn_IsFalse_AndTrueAgainAfterResume()
    {
        var m = FixedSuspended();

        Assert.False(m.IsValidOn(InWindow));

        m.Resume(ResumedAt);

        Assert.True(m.IsValidOn(InWindow));
    }

    [Fact]
    public void Resume_RestoresConsumption_ForCountedAndUnlimited()
    {
        var counted = FixedSuspended(visits: 3);
        var unlimited = FixedSuspended(isUnlimited: true);

        counted.Resume(ResumedAt);
        unlimited.Resume(ResumedAt);

        Assert.True(counted.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), InWindow, ResumedAt));
        Assert.Equal(2, counted.RemainingVisits);
        Assert.True(unlimited.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), InWindow, ResumedAt));
        Assert.Equal(0, unlimited.RemainingVisits);
    }

    [Fact]
    public void Resume_DoesNotRevive_BalanceConsumedVisitsOrTheWindow()
    {
        var m = Fixed(visits: 3);
        var attendanceId = Guid.NewGuid();
        m.TryConsumeVisit(attendanceId, Guid.NewGuid(), InWindow, ResumedAt);
        m.Suspend("admin_action");

        m.Resume(ResumedAt);

        Assert.Equal(MembershipStatus.Active, m.Status);
        Assert.Equal(2, m.RemainingVisits);
        Assert.Equal(attendanceId, Assert.Single(m.ConsumedVisits).AttendanceId);
        Assert.Equal(FixedFrom, m.ValidFrom);
        Assert.Equal(FixedUntil, m.ValidUntil);
    }

    [Fact]
    public void Resume_AfterTheLastValidDay_IsActiveByStatus_ButUnusable()
    {
        var m = FixedSuspended();

        m.Resume(new DateTimeOffset(2026, 2, 2, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(MembershipStatus.Active, m.Status);
        Assert.False(m.IsValidOn(AfterWindow));
        var ex = Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), AfterWindow, ResumedAt));
        Assert.Equal(Expired, ex.Message);
        Assert.Equal(FixedUntil, m.ValidUntil);
    }

    [Fact]
    public void Resume_ThenSuspendAgain_RaisesASecondSuspension()
    {
        var m = FixedSuspended();

        m.Resume(ResumedAt);
        m.Suspend("second");

        Assert.Equal(MembershipStatus.Suspended, m.Status);
        Assert.Equal(2, m.DomainEvents.OfType<MembershipSuspended>().Count());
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

        // The boundaries come back as DAYS, not as the instants passed in (#3075). This assertion used to
        // read `Assert.Equal(from, m.ValidFrom)` and pinned the old round-trip; normalisation deliberately
        // ends it, and the field it round-tripped — a time of day on a membership boundary — never meant
        // anything.
        Assert.Equal(DateOnly.FromDateTime(from.Date), m.ValidFromDate);
        Assert.Equal(DateOnly.FromDateTime(until.Date), m.ValidUntilDate);
        Assert.Equal(TimeSpan.Zero, m.ValidFrom.TimeOfDay);
        Assert.Equal(TimeSpan.Zero, m.ValidUntil.TimeOfDay);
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
    public void UpdateDetails_BlankPlanName_IsADomainErrorWithAKey()
    {
        var m = Active();
        var ex = Assert.Throws<InvalidOperationException>(() => m.UpdateDetails("  ", 5, false, Now, Future));
        Assert.Equal(PlanNameInvalid, ex.Message);
    }

    [Fact]
    public void AUD_MEMB_004_UpdateDetails_PlanNameLongerThanTheColumn_IsADomainError()
    {
        var m = Active();
        var tooLong = new string('x', Membership.PlanNameMaxLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            m.UpdateDetails(tooLong, 5, false, FixedFrom, FixedUntil));
        Assert.Equal(PlanNameInvalid, ex.Message);
    }

    [Fact]
    public void UpdateDetails_PlanNameOfExactlyTheColumnLength_AfterTrim_IsAccepted()
    {
        var m = Active();
        var name = new string('x', Membership.PlanNameMaxLength);

        m.UpdateDetails($"  {name}  ", 5, false, FixedFrom, FixedUntil);

        Assert.Equal(name, m.PlanName);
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
    public void UpdateDetails_SuspendedMembership_IsAllowed()
    {
        var m = Active();
        m.Suspend("reason");
        m.UpdateDetails("Corrected", 8, isUnlimited: false, Now, Future);

        Assert.Equal("Corrected", m.PlanName);
        Assert.Equal(MembershipStatus.Suspended, m.Status);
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
    public void HasLapsedOn_IsFalseOnTheLastDay_AndTrueTheDayAfter_WhateverTheStatus()
    {
        var m = SoldUntil20August();

        Assert.False(m.HasLapsedOn(LastDay));
        Assert.True(m.HasLapsedOn(LastDay.AddDays(1)));
        Assert.Equal(MembershipStatus.Active, m.Status);
    }

    [Fact]
    public void Table_ResumedAfterTheLastDay_IsActiveByStatusAndUnusable()
    {
        var m = SoldUntil20August();
        m.Suspend("admin_action");
        m.Resume(ResumedAt);

        Assert.Equal(MembershipStatus.Active, m.Status);
        Assert.False(m.IsValidOn(LastDay.AddDays(1)));
        Assert.True(m.HasLapsedOn(LastDay.AddDays(1)));
    }

    [Fact]
    public void Table_SuspendedPastTheLastDay_IsUnusableAndLapsed()
    {
        var m = SoldUntil20August();
        m.Suspend("admin_action");

        Assert.False(m.IsValidOn(LastDay.AddDays(1)));
        Assert.True(m.HasLapsedOn(LastDay.AddDays(1)));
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

        var ex = Assert.Throws<InvalidOperationException>(() =>
            m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), LastDay.AddDays(1), Now));
        Assert.Equal("membership.expired", ex.Message);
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

    // ── #3075 — the aggregate GUARANTEES its own precondition ────────────
    //
    // ValidUntilDate reads the UTC date component, which was correct only WHILE every caller happened to
    // pass a zero offset. These pin the normalisation that makes it correct by construction. The first is
    // the one that matters: it fails if NormaliseToDayBoundary ever reads `UtcDateTime.Date` instead of
    // `.Date` — the single line where this fix would silently become a worse, IRREVERSIBLE version of the
    // #3066 defect, because the shifted day would then be written to storage rather than merely computed.

    [Fact]
    public void Create_OffsetCarryingMidnight_KeepsTheDayTheOperatorChose()
    {
        var kyivMidnight = new DateTimeOffset(2026, 8, 20, 0, 0, 0, TimeSpan.FromHours(3));
        var m = Membership.Create(
            Tenant, Client, "Monthly", 5,
            new DateTimeOffset(2026, 7, 20, 0, 0, 0, TimeSpan.FromHours(3)), kyivMidnight);

        Assert.Equal(new DateOnly(2026, 8, 20), m.ValidUntilDate);
        Assert.True(m.IsValidOn(LastDay));
        Assert.False(m.IsValidOn(LastDay.AddDays(1)));
    }

    [Fact]
    public void Create_NormalisesStoredBoundariesToMidnightUtc()
    {
        var m = Membership.Create(
            Tenant, Client, "Monthly", 5,
            new DateTimeOffset(2026, 7, 20, 9, 15, 0, TimeSpan.FromHours(3)),
            new DateTimeOffset(2026, 8, 20, 14, 30, 0, TimeSpan.FromHours(3)));

        Assert.Equal(TimeSpan.Zero, m.ValidUntil.Offset);
        Assert.Equal(TimeSpan.Zero, m.ValidUntil.TimeOfDay);
        Assert.Equal(new DateTimeOffset(2026, 8, 20, 0, 0, 0, TimeSpan.Zero), m.ValidUntil);
        Assert.Equal(new DateTimeOffset(2026, 7, 20, 0, 0, 0, TimeSpan.Zero), m.ValidFrom);
    }

    // A time of day is normalised away, NOT rejected: the admin field is datetime-local, so an operator may
    // legitimately type 14:30, and a time of day is meaningless for a membership boundary. Throwing would
    // turn a harmless input into a usability regression.
    [Fact]
    public void Create_TimeOfDayComponent_IsNormalisedNotRejected()
    {
        var m = Membership.Create(
            Tenant, Client, "Monthly", 5,
            new DateTimeOffset(2026, 8, 20, 14, 30, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 8, 20, 23, 45, 0, TimeSpan.Zero));

        Assert.Equal(new DateOnly(2026, 8, 20), m.ValidFromDate);
        Assert.Equal(new DateOnly(2026, 8, 20), m.ValidUntilDate);
        Assert.True(m.IsValidOn(LastDay));
    }

    [Fact]
    public void UpdateDetails_OffsetCarryingMidnight_KeepsTheDayTheOperatorChose()
    {
        var m = Active(visits: 5);
        m.UpdateDetails(
            "Quarterly", 20, isUnlimited: false,
            new DateTimeOffset(2026, 7, 20, 0, 0, 0, TimeSpan.FromHours(3)),
            new DateTimeOffset(2026, 8, 20, 0, 0, 0, TimeSpan.FromHours(3)));

        Assert.Equal(new DateOnly(2026, 8, 20), m.ValidUntilDate);
        Assert.Equal(TimeSpan.Zero, m.ValidUntil.Offset);
        Assert.True(m.IsValidOn(LastDay));
    }

    [Fact]
    public void Create_EndDateBeforeStartDate_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Membership.Create(
            Tenant, Client, "Backwards", 5,
            new DateTimeOffset(2026, 8, 20, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 8, 19, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal("membership.invalid_validity_period", ex.Message);
    }

    // ── #6770 ────────────────────────────────────────────────────────────

    [Fact]
    public void Create_WithoutAPlan_DoesNotCoverIndividualSessions() =>
        Assert.False(Membership.Create(Tenant, Client, "Monthly", 8, Now.AddDays(-1), Future).CoversIndividualSessions);

    [Fact]
    public void Create_CopiesIndividualCoverageFromThePlanTerms() =>
        Assert.True(Membership.Create(
            Tenant, Client, "Monthly", 8, Now.AddDays(-1), Future, scope: PlanScope.Group | PlanScope.Individual).CoversIndividualSessions);

    // ── IsExpiringOn (#7332) ─────────────────────────────────────────────

    private static readonly DateOnly ExpiryToday = new(2026, 6, 10);

    private static Membership Window(int visits, int daysLeft, bool unlimited = false) =>
        Membership.Create(Tenant, Client, "Plan", visits, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(ExpiryToday.AddDays(daysLeft).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), unlimited);

    [Fact]
    public void IsExpiringOn_LastVisitLeft_IsExpiring_EvenWithMonthsToGo()
        => Assert.True(Window(visits: Membership.ExpiringVisitsThreshold, daysLeft: 90).IsExpiringOn(ExpiryToday));

    [Fact]
    public void IsExpiringOn_TwoVisitsAndFarEnd_IsNot()
        => Assert.False(Window(visits: Membership.ExpiringVisitsThreshold + 1, daysLeft: 90).IsExpiringOn(ExpiryToday));

    [Theory]
    [InlineData(0, true)]
    [InlineData(7, true)]
    [InlineData(8, false)]
    public void IsExpiringOn_ByDays_ThresholdIsInclusive(int daysLeft, bool expected)
        => Assert.Equal(expected, Window(visits: 20, daysLeft).IsExpiringOn(ExpiryToday));

    [Fact]
    public void IsExpiringOn_Unlimited_IsJudgedByDaysOnly()
    {
        Assert.False(Window(visits: 0, daysLeft: 30, unlimited: true).IsExpiringOn(ExpiryToday));
        Assert.True(Window(visits: 0, daysLeft: 3, unlimited: true).IsExpiringOn(ExpiryToday));
    }

    [Fact]
    public void IsExpiringOn_Lapsed_Suspended_OrSpent_IsNot()
    {
        Assert.False(Window(visits: 5, daysLeft: -1).IsExpiringOn(ExpiryToday));

        var paused = Window(visits: 5, daysLeft: 2);
        paused.Suspend("pause");
        Assert.False(paused.IsExpiringOn(ExpiryToday));

        var spent = Window(visits: 1, daysLeft: 2);
        spent.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), ExpiryToday, Now);
        Assert.False(spent.IsExpiringOn(ExpiryToday));
    }

    [Fact]
    public void IsExpiringOn_AfterExtend_NoLongerExpiringByDays()
    {
        var m = Window(visits: 20, daysLeft: 2);
        Assert.True(m.IsExpiringOn(ExpiryToday));

        m.Extend(new DateTimeOffset(ExpiryToday.AddDays(60).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), Now);

        Assert.False(m.IsExpiringOn(ExpiryToday));
    }

    // ── Extend (#7601) ───────────────────────────────────────────────────

    private static readonly DateTimeOffset ExtendedUntil = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Extend_MovesOnlyTheEnd_AndRaisesMembershipExtended()
    {
        var m = Fixed(visits: 4);

        m.Extend(ExtendedUntil, ResumedAt);

        Assert.Equal(ExtendedUntil, m.ValidUntil);
        Assert.Equal(FixedFrom, m.ValidFrom);
        Assert.Equal(4, m.RemainingVisits);
        Assert.Equal(MembershipStatus.Active, m.Status);
        var evt = Assert.Single(m.DomainEvents.OfType<MembershipExtended>());
        Assert.Equal(FixedUntil, evt.PreviousValidUntil);
        Assert.Equal(ExtendedUntil, evt.NewValidUntil);
        Assert.Equal(ResumedAt, evt.OccurredAt);
    }

    [Fact]
    public void Extend_NormalisesTheNewEndToTheDayTheCallerChose()
    {
        var m = Fixed();

        m.Extend(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.FromHours(3)), ResumedAt);

        Assert.Equal(new DateOnly(2026, 3, 1), m.ValidUntilDate);
        Assert.Equal(TimeSpan.Zero, m.ValidUntil.Offset);
    }

    [Theory]
    [InlineData(2026, 2, 1)]
    [InlineData(2026, 1, 20)]
    public void Extend_SameOrEarlierDay_IsRefused_AndChangesNothing(int y, int mo, int d)
    {
        var m = Fixed();

        var ex = Assert.Throws<InvalidOperationException>(
            () => m.Extend(new DateTimeOffset(y, mo, d, 0, 0, 0, TimeSpan.Zero), ResumedAt));

        Assert.Equal("membership.extension_not_later", ex.Message);
        Assert.Equal(FixedUntil, m.ValidUntil);
        Assert.Empty(m.DomainEvents.OfType<MembershipExtended>());
    }

    [Fact]
    public void Extend_Suspended_StaysSuspended_UntilResumed()
    {
        var m = FixedSuspended();

        m.Extend(ExtendedUntil, ResumedAt);

        Assert.Equal(MembershipStatus.Suspended, m.Status);
        Assert.False(m.IsValidOn(InWindow));
        m.Resume(ResumedAt);
        Assert.True(m.IsValidOn(new DateOnly(2026, 2, 15)));
    }

    [Fact]
    public void Extend_Lapsed_ReadPathsAgree_ItIsUsableAgain()
    {
        var m = Fixed();
        Assert.True(m.HasLapsedOn(AfterWindow));
        Assert.False(m.IsValidOn(AfterWindow));

        m.Extend(ExtendedUntil, ResumedAt);

        Assert.False(m.HasLapsedOn(AfterWindow));
        Assert.True(m.IsValidOn(AfterWindow));
        Assert.True(m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), AfterWindow, ResumedAt));
    }

    [Fact]
    public void PauseResumeExtend_ThePausedDaysAreGivenBack_ReadPathsAgreeAtEachStep()
    {
        var m = Fixed(visits: 2);
        var day = new DateOnly(2026, 1, 31);

        m.Suspend("holiday");
        Assert.False(m.IsValidOn(day));
        Assert.Throws<InvalidOperationException>(() => m.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), day, ResumedAt));

        m.Resume(ResumedAt);
        m.Extend(FixedUntil.AddDays(14), ResumedAt);

        Assert.True(m.IsValidOn(day));
        Assert.True(m.IsValidOn(new DateOnly(2026, 2, 10)));
        Assert.Equal(2, m.RemainingVisits);
    }
}
