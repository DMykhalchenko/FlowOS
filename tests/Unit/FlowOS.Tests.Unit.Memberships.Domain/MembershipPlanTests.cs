using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

public sealed class MembershipPlanTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MembershipClientId Client = MembershipClientId.New();

    private static MembershipPlan Plan(
        int visits = 8, bool unlimited = false, int days = 30, long price = 120_000) =>
        MembershipPlan.Create(Tenant, "8 занять", visits, unlimited, days, price);

    // ── Create ───────────────────────────────────────────────────────────

    [Fact]
    public void Create_ValidInput_EmitsMembershipPlanCreatedAndIsActive()
    {
        var p = Plan();

        Assert.True(p.IsActive);
        var evt = Assert.Single(p.DomainEvents.OfType<MembershipPlanCreated>());
        Assert.Equal("8 занять", evt.Name);
        Assert.Equal(8, evt.VisitCount);
        Assert.Equal(30, evt.ValidityDays);
        Assert.Equal(120_000, evt.PriceKopecks);
    }

    [Fact]
    public void Create_TrimsName()
    {
        var p = MembershipPlan.Create(Tenant, "  Місячний  ", 8, false, 30, 100);
        Assert.Equal("Місячний", p.Name);
    }

    [Fact]
    public void Create_BlankName_Throws()
    {
        Assert.Throws<ArgumentException>(() => MembershipPlan.Create(Tenant, "   ", 8, false, 30, 100));
    }

    [Fact]
    public void Create_ZeroVisitsOnCountedPlan_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Plan(visits: 0));
        Assert.Equal("membership.plan_visits_invalid", ex.Message);
    }

    [Fact]
    public void Create_UnlimitedPlan_IgnoresVisitCount()
    {
        var p = Plan(visits: 0, unlimited: true);

        Assert.True(p.IsUnlimited);
        Assert.Equal(0, p.VisitCount);
        Assert.Equal(0, p.InitialVisits);
    }

    [Fact]
    public void Create_NameLongerThanTheColumn_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            MembershipPlan.Create(Tenant, new string('x', 129), 8, false, 30, 100));
        Assert.Equal("membership.plan_name_invalid", ex.Message);
    }

    [Fact]
    public void Create_NameAtTheColumnLimit_IsAccepted()
    {
        var p = MembershipPlan.Create(Tenant, new string('x', 128), 8, false, 30, 100);
        Assert.Equal(128, p.Name.Length);
    }

    // The length is checked against the TRIMMED name, because that is what gets stored — padding must not
    // be able to fail a name that fits.
    [Fact]
    public void Create_NameFittingOnlyAfterTrim_IsAccepted()
    {
        var p = MembershipPlan.Create(Tenant, "  " + new string('x', 128) + "  ", 8, false, 30, 100);
        Assert.Equal(128, p.Name.Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(366)]
    public void Create_ValidityDaysOutOfRange_Throws(int days)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Plan(days: days));
        Assert.Equal("membership.plan_duration_invalid", ex.Message);
    }

    // The ceiling exists so an absurd duration is refused where it is AUTHORED. Without it the plan saves
    // fine and ValidityWindowFrom throws on every later purchase, far from the form that caused it.
    [Fact]
    public void ValidityWindowFrom_AtTheCeiling_StillComputes()
    {
        var (from, until) = Plan(days: 365).ValidityWindowFrom(new DateOnly(2026, 8, 10));
        Assert.Equal(364, (until - from).Days);
    }

    // #8679 (3) — the price has an upper sanity bound; the bound itself is allowed.
    [Fact]
    public void Create_PriceAboveTheBound_Throws_AndTheBoundItselfIsAllowed()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Plan(price: MembershipPlan.PriceKopecksMax + 1));
        Assert.Equal("membership.plan_price_invalid", ex.Message);

        Assert.Equal(MembershipPlan.PriceKopecksMax, Plan(price: MembershipPlan.PriceKopecksMax).PriceKopecks);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_NonPositivePrice_Throws(long price)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Plan(price: price));
        Assert.Equal("membership.plan_price_invalid", ex.Message);
    }

    // ── ValidityWindowFrom ───────────────────────────────────────────────
    //
    // The off-by-one that this method exists to compute once (#3729). ValidityDays counts INCLUSIVELY, and
    // the naive `firstDay.AddDays(ValidityDays)` gives away a day nobody sold.

    [Fact]
    public void ValidityWindowFrom_OneDayPlan_EndsOnTheSameDay()
    {
        var (from, until) = Plan(days: 1).ValidityWindowFrom(new DateOnly(2026, 8, 10));

        Assert.Equal(new DateTimeOffset(new DateTime(2026, 8, 10), TimeSpan.Zero), from);
        Assert.Equal(from, until);
    }

    [Fact]
    public void ValidityWindowFrom_ThirtyDayPlan_SpansThirtyInclusiveDays()
    {
        var (from, until) = Plan(days: 30).ValidityWindowFrom(new DateOnly(2026, 8, 10));

        Assert.Equal(new DateTimeOffset(new DateTime(2026, 9, 8), TimeSpan.Zero), until);
        Assert.Equal(29, (until - from).Days);
    }

    [Fact]
    public void ValidityWindowFrom_BothEndsAreMidnightUtc()
    {
        var (from, until) = Plan(days: 7).ValidityWindowFrom(new DateOnly(2026, 8, 10));

        Assert.Equal(TimeSpan.Zero, from.Offset);
        Assert.Equal(TimeSpan.Zero, until.Offset);
        Assert.Equal(TimeSpan.Zero, from.TimeOfDay);
        Assert.Equal(TimeSpan.Zero, until.TimeOfDay);
    }

    // The DoD's real requirement: a plan can never describe a window Membership.Create refuses. Asserted by
    // handing the plan's own output to that aggregate rather than by re-stating its rule here — a restated
    // rule is a copy that drifts, and this pair is exactly where a drift costs a customer a paid day (#3066).
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(365)]
    public void ValidityWindowFrom_ProducesAWindowMembershipCreateAccepts(int days)
    {
        var plan = Plan(days: days);
        var (from, until) = plan.ValidityWindowFrom(new DateOnly(2026, 8, 10));

        var membership = Membership.Create(
            Tenant, Client, plan.Name, plan.InitialVisits, from, until, plan.IsUnlimited);

        Assert.Equal(new DateOnly(2026, 8, 10), membership.ValidFromDate);
        Assert.True(membership.IsValidOn(new DateOnly(2026, 8, 10)));
        Assert.True(membership.IsValidOn(membership.ValidUntilDate));
        Assert.False(membership.IsValidOn(membership.ValidUntilDate.AddDays(1)));
    }

    // ── D21-M2 / D21-K5 (DEC-252, #7425): 1–100 visits, 1–365 days, applied on create and on edit of that field ──

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void Create_VisitsAtTheBounds_Succeed(int visits) => Assert.Equal(visits, Plan(visits: visits).VisitCount);

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Create_VisitsOutOfRange_Throws(int visits)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Plan(visits: visits));
        Assert.Equal("membership.plan_visits_invalid", ex.Message);
    }

    [Fact]
    public void Create_UnlimitedIgnoresTheVisitBound() => Assert.True(Plan(visits: 500, unlimited: true).IsUnlimited);

    [Theory]
    [InlineData(1)]
    [InlineData(365)]
    public void Create_ValidityDaysAtTheBounds_Succeed(int days) => Assert.Equal(days, Plan(days: days).ValidityDays);

    // A plan stored before the bounds, materialised the way EF does it (private setters), not through Create.
    private static MembershipPlan Legacy(int visits, int days)
    {
        var plan = Plan();
        typeof(MembershipPlan).GetProperty(nameof(MembershipPlan.VisitCount))!.SetValue(plan, visits);
        typeof(MembershipPlan).GetProperty(nameof(MembershipPlan.ValidityDays))!.SetValue(plan, days);
        return plan;
    }

    [Fact]
    public void ALegacyPlanOver_TheBounds_StaysReadableAndItsWindowStillComputes()
    {
        var legacy = Legacy(visits: 200, days: 400);

        var (from, until) = legacy.ValidityWindowFrom(new DateOnly(2026, 8, 10));

        Assert.Equal(200, legacy.VisitCount);
        Assert.Equal(from.AddDays(399), until);
    }

    [Fact]
    public void EditingTheLegacyPlansPrice_DoesNotRevalidateItsVisitsOrDays()
    {
        var legacy = Legacy(visits: 200, days: 400);

        legacy.UpdateDetails(legacy.Name, 200, false, 400, 150_000, legacy.Scope);

        Assert.Equal(150_000, legacy.PriceKopecks);
        Assert.Equal(200, legacy.VisitCount);
        Assert.Equal(400, legacy.ValidityDays);
    }

    [Fact]
    public void EditingTheLegacyPlansVisits_IsJudgedByTheBound()
    {
        var legacy = Legacy(visits: 200, days: 400);

        var ex = Assert.Throws<InvalidOperationException>(
            () => legacy.UpdateDetails(legacy.Name, 150, false, 400, legacy.PriceKopecks, legacy.Scope));

        Assert.Equal("membership.plan_visits_invalid", ex.Message);
    }

    [Fact]
    public void EditingTheLegacyPlansDays_IsJudgedByTheBound()
    {
        var legacy = Legacy(visits: 200, days: 400);

        var ex = Assert.Throws<InvalidOperationException>(
            () => legacy.UpdateDetails(legacy.Name, 200, false, 366, legacy.PriceKopecks, legacy.Scope));

        Assert.Equal("membership.plan_duration_invalid", ex.Message);
    }

    [Fact]
    public void EditingTheLegacyPlanBackIntoTheBounds_Succeeds()
    {
        var legacy = Legacy(visits: 200, days: 400);

        legacy.UpdateDetails(legacy.Name, 100, false, 365, legacy.PriceKopecks, legacy.Scope);

        Assert.Equal(100, legacy.VisitCount);
        Assert.Equal(365, legacy.ValidityDays);
    }

    [Fact]
    public void Edit_PriceToZero_IsStillRefused()
    {
        var p = Plan();

        var ex = Assert.Throws<InvalidOperationException>(() => p.UpdateDetails(p.Name, 8, false, 30, 0, p.Scope));

        Assert.Equal("membership.plan_price_invalid", ex.Message);
    }

    // ── UpdateDetails ────────────────────────────────────────────────────

    [Fact]
    public void UpdateDetails_ReplacesSellableTerms()
    {
        var p = Plan();

        p.UpdateDetails("12 занять", 12, false, 60, 160_000, scope: PlanScope.Group);

        Assert.Equal("12 занять", p.Name);
        Assert.Equal(12, p.VisitCount);
        Assert.Equal(60, p.ValidityDays);
        Assert.Equal(160_000, p.PriceKopecks);
    }

    // Without this event a projection built from MembershipPlanCreated keeps the launch price forever,
    // because nothing else ever reports the change (#3740).
    [Fact]
    public void UpdateDetails_EmitsMembershipPlanUpdatedCarryingTheNewTerms()
    {
        var p = Plan();
        p.ClearDomainEvents();

        p.UpdateDetails("12 занять", 12, false, 60, 160_000, scope: PlanScope.Group);

        var evt = Assert.Single(p.DomainEvents.OfType<MembershipPlanUpdated>());
        Assert.Equal("12 занять", evt.Name);
        Assert.Equal(12, evt.VisitCount);
        Assert.Equal(60, evt.ValidityDays);
        Assert.Equal(160_000, evt.PriceKopecks);
    }

    [Fact]
    public void UpdateDetails_RejectedEdit_EmitsNothing()
    {
        var p = Plan();
        p.ClearDomainEvents();

        Assert.Throws<InvalidOperationException>(() => p.UpdateDetails("12 занять", 12, false, 60, 0, scope: PlanScope.Group));

        Assert.Empty(p.DomainEvents);
    }

    [Fact]
    public void UpdateDetails_EnforcesTheSameInvariantsAsCreate()
    {
        var p = Plan();

        Assert.Equal("membership.plan_visits_invalid",
            Assert.Throws<InvalidOperationException>(() => p.UpdateDetails("x", 0, false, 30, 100, scope: PlanScope.Group)).Message);
        Assert.Equal("membership.plan_duration_invalid",
            Assert.Throws<InvalidOperationException>(() => p.UpdateDetails("x", 8, false, 0, 100, scope: PlanScope.Group)).Message);
        Assert.Equal("membership.plan_price_invalid",
            Assert.Throws<InvalidOperationException>(() => p.UpdateDetails("x", 8, false, 30, 0, scope: PlanScope.Group)).Message);
    }

    [Fact]
    public void UpdateDetails_RejectedEdit_LeavesThePlanUntouched()
    {
        var p = Plan();

        Assert.Throws<InvalidOperationException>(() => p.UpdateDetails("12 занять", 12, false, 60, 0, scope: PlanScope.Group));

        Assert.Equal("8 занять", p.Name);
        Assert.Equal(8, p.VisitCount);
        Assert.Equal(30, p.ValidityDays);
        Assert.Equal(120_000, p.PriceKopecks);
    }

    // ── Activate / Deactivate ────────────────────────────────────────────

    [Fact]
    public void Deactivate_WithdrawsFromSale_EmitsEvent()
    {
        var p = Plan();
        p.ClearDomainEvents();

        p.Deactivate();

        Assert.False(p.IsActive);
        Assert.Single(p.DomainEvents.OfType<MembershipPlanDeactivated>());
    }

    [Fact]
    public void Deactivate_IsIdempotentOnRepeat()
    {
        var p = Plan();
        p.Deactivate();
        p.ClearDomainEvents();

        p.Deactivate();

        Assert.False(p.IsActive);
        Assert.Empty(p.DomainEvents.OfType<MembershipPlanDeactivated>());
    }

    [Fact]
    public void Activate_ReturnsToSale_EmitsEvent()
    {
        var p = Plan();
        p.Deactivate();
        p.ClearDomainEvents();

        p.Activate();

        Assert.True(p.IsActive);
        Assert.Single(p.DomainEvents.OfType<MembershipPlanActivated>());
    }

    [Fact]
    public void Activate_IsIdempotentOnAnAlreadyActivePlan()
    {
        var p = Plan();
        p.ClearDomainEvents();

        p.Activate();

        Assert.True(p.IsActive);
        Assert.Empty(p.DomainEvents.OfType<MembershipPlanActivated>());
    }

    [Fact]
    public void Deactivate_StillAllowsEditing()
    {
        var p = Plan();
        p.Deactivate();

        p.UpdateDetails("12 занять", 12, false, 60, 160_000, scope: PlanScope.Group);

        Assert.Equal("12 занять", p.Name);
        Assert.False(p.IsActive);
    }

    // ── Non-cascade ──────────────────────────────────────────────────────

    // Withdrawing a plan from sale must never revoke what someone already paid for. The membership is
    // issued from the plan's terms and then stands alone — asserted here against a real Membership rather
    // than by observing that no FK exists, because "there is no link" is a claim about the code and this is
    // a claim about the customer.
    [Fact]
    public void Deactivate_DoesNotAffectAMembershipAlreadyIssuedFromThePlan()
    {
        var plan = Plan(visits: 8, days: 30);
        var day = new DateOnly(2026, 8, 10);
        var (from, until) = plan.ValidityWindowFrom(day);
        var membership = Membership.Create(Tenant, Client, plan.Name, plan.InitialVisits, from, until);

        plan.Deactivate();

        Assert.True(membership.IsValidOn(day));
        Assert.Equal(MembershipStatus.Active, membership.Status);
        Assert.Equal(8, membership.RemainingVisits);
    }

    [Fact]
    public void UpdateDetails_DoesNotRepriceAMembershipAlreadyIssuedFromThePlan()
    {
        var plan = Plan(visits: 8, days: 30);
        var (from, until) = plan.ValidityWindowFrom(new DateOnly(2026, 8, 10));
        var membership = Membership.Create(Tenant, Client, plan.Name, plan.InitialVisits, from, until);

        plan.UpdateDetails("8 занять", 4, false, 10, 999_000, scope: PlanScope.Group);

        Assert.Equal(8, membership.RemainingVisits);
        Assert.Equal(new DateOnly(2026, 9, 8), membership.ValidUntilDate);
    }

    // ── #6770 CoversIndividualSessions ───────────────────────────────────

    [Fact]
    public void Create_WithoutDeclaringIndividualCoverage_DoesNotCoverThem()
    {
        var p = Plan();

        Assert.False(p.CoversIndividualSessions);
        Assert.False(Assert.Single(p.DomainEvents.OfType<MembershipPlanCreated>()).CoversIndividualSessions);
    }

    [Fact]
    public void Create_DeclaringIndividualCoverage_StoresItAndReportsItOnTheEvent()
    {
        var p = MembershipPlan.Create(Tenant, "8 занять", 8, false, 30, 120_000, scope: PlanScope.Group | PlanScope.Individual);

        Assert.True(p.CoversIndividualSessions);
        Assert.True(Assert.Single(p.DomainEvents.OfType<MembershipPlanCreated>()).CoversIndividualSessions);
    }

    [Fact]
    public void UpdateDetails_ChangesIndividualCoverageAndReportsItOnTheEvent()
    {
        var p = Plan();
        p.ClearDomainEvents();

        p.UpdateDetails("8 занять", 8, false, 30, 120_000, scope: PlanScope.Group | PlanScope.Individual);

        Assert.True(p.CoversIndividualSessions);
        Assert.True(Assert.Single(p.DomainEvents.OfType<MembershipPlanUpdated>()).CoversIndividualSessions);
    }

    [Fact]
    public void UpdateDetails_OmittingIndividualCoverage_RevertsToNotCovering()
    {
        var p = MembershipPlan.Create(Tenant, "8 занять", 8, false, 30, 120_000, scope: PlanScope.Group | PlanScope.Individual);

        p.UpdateDetails("8 занять", 8, false, 30, 120_000, scope: PlanScope.Group);

        Assert.False(p.CoversIndividualSessions);
    }
}
