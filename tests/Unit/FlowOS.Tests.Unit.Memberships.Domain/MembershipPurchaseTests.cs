using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

public sealed class MembershipPurchaseTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MembershipClientId Client = MembershipClientId.New();
    private static readonly DateTimeOffset Now = new(new DateTime(2026, 8, 10, 9, 0, 0), TimeSpan.Zero);

    private static MembershipPlan Plan(int visits = 8, bool unlimited = false, int days = 30, long price = 120_000) =>
        MembershipPlan.Create(Tenant, "8 занять", visits, unlimited, days, price);

    private static MembershipPurchase Requested() => MembershipPurchase.Request(Plan(), Client, Now);

    // ── Request ──────────────────────────────────────────────────────────

    [Fact]
    public void Request_SnapshotsThePlanTerms_AndEmitsRequested()
    {
        var plan = Plan();
        var purchase = MembershipPurchase.Request(plan, Client, Now);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        Assert.Equal(plan.Id, purchase.PlanId);
        Assert.Equal(plan.TenantId, purchase.TenantId);
        Assert.Equal("8 занять", purchase.PlanName);
        Assert.Equal(8, purchase.VisitCount);
        Assert.Equal(30, purchase.ValidityDays);
        Assert.Equal(120_000, purchase.PriceKopecks);
        Assert.Equal(Now, purchase.RequestedAt);
        Assert.Null(purchase.MembershipId);

        var evt = Assert.Single(purchase.DomainEvents.OfType<MembershipPurchaseRequested>());
        Assert.Equal(120_000, evt.PriceKopecks);
        Assert.Equal(plan.Id, evt.PlanId);
    }

    [Fact]
    public void Request_InactivePlan_IsRefused()
    {
        var plan = Plan();
        plan.Deactivate();

        var ex = Assert.Throws<InvalidOperationException>(() => MembershipPurchase.Request(plan, Client, Now));
        Assert.Equal("membership.plan_not_available", ex.Message);
    }

    // THE reason the snapshot exists: a plan may be re-priced or withdrawn between the client pressing buy
    // and the payment landing. Reading the live plan at completion would charge one price and grant
    // another's terms, silently.
    [Fact]
    public void Request_SnapshotDoesNotFollowLaterPlanEdits()
    {
        var plan = Plan();
        var purchase = MembershipPurchase.Request(plan, Client, Now);

        plan.UpdateDetails("12 занять", 12, false, 60, 999_000, scope: PlanScope.Group);
        plan.Deactivate();

        Assert.Equal("8 занять", purchase.PlanName);
        Assert.Equal(8, purchase.VisitCount);
        Assert.Equal(30, purchase.ValidityDays);
        Assert.Equal(120_000, purchase.PriceKopecks);
    }

    [Fact]
    public void Request_UnlimitedPlan_SnapshotsZeroVisitsAndTheFlag()
    {
        var purchase = MembershipPurchase.Request(Plan(visits: 0, unlimited: true), Client, Now);

        Assert.True(purchase.IsUnlimited);
        Assert.Equal(0, purchase.VisitCount);
        Assert.Equal(0, purchase.InitialVisits);
    }

    // ── Complete ─────────────────────────────────────────────────────────

    [Fact]
    public void Complete_RecordsTheMembership_AndEmitsCompleted()
    {
        var purchase = Requested();
        var membershipId = MembershipId.New();
        purchase.ClearDomainEvents();

        purchase.Complete(membershipId, Now.AddMinutes(3));

        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal(membershipId, purchase.MembershipId);
        Assert.Equal(Now.AddMinutes(3), purchase.CompletedAt);
        var evt = Assert.Single(purchase.DomainEvents.OfType<MembershipPurchaseCompleted>());
        Assert.Equal(membershipId, evt.MembershipId);
    }

    // The outbox delivers at least once (ADR-0015), so #3737's handler WILL see the same event twice. The
    // second delivery must not emit a second event — a consumer counting completions would otherwise report
    // two sales for one payment.
    [Fact]
    public void Complete_SameMembershipTwice_IsIdempotentNoOp()
    {
        var purchase = Requested();
        var membershipId = MembershipId.New();
        purchase.Complete(membershipId, Now);
        purchase.ClearDomainEvents();

        purchase.Complete(membershipId, Now.AddHours(1));

        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal(Now, purchase.CompletedAt);
        Assert.Empty(purchase.DomainEvents.OfType<MembershipPurchaseCompleted>());
    }

    // A DIFFERENT membership id is not a redelivery — it means two memberships were created for one
    // payment. Swallowing that as "idempotent" makes the duplicate permanent and unobservable.
    [Fact]
    public void Complete_WithADifferentMembership_IsRefused()
    {
        var purchase = Requested();
        purchase.Complete(MembershipId.New(), Now);

        var ex = Assert.Throws<InvalidOperationException>(() => purchase.Complete(MembershipId.New(), Now));
        Assert.Equal("membership.purchase_already_completed", ex.Message);
    }

    [Fact]
    public void Complete_AfterCancellation_IsRefused()
    {
        var purchase = Requested();
        purchase.Cancel("payment_expired", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => purchase.Complete(MembershipId.New(), Now));
        Assert.Equal("membership.purchase_cancelled", ex.Message);
        Assert.Null(purchase.MembershipId);
    }

    // ── Cancel ───────────────────────────────────────────────────────────

    [Fact]
    public void Cancel_MarksCancelled_AndEmitsCancelled()
    {
        var purchase = Requested();
        purchase.ClearDomainEvents();

        purchase.Cancel("payment_failed", Now.AddMinutes(5));

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.Equal("payment_failed", purchase.CancellationReason);
        Assert.Equal(Now.AddMinutes(5), purchase.CancelledAt);
        var evt = Assert.Single(purchase.DomainEvents.OfType<MembershipPurchaseCancelled>());
        Assert.Equal("payment_failed", evt.ReasonCode);
    }

    [Fact]
    public void Cancel_IsIdempotentOnRepeat()
    {
        var purchase = Requested();
        purchase.Cancel("payment_expired", Now);
        purchase.ClearDomainEvents();

        purchase.Cancel("payment_expired", Now.AddHours(1));

        Assert.Equal(Now, purchase.CancelledAt);
        Assert.Empty(purchase.DomainEvents.OfType<MembershipPurchaseCancelled>());
    }

    // Cancelling a completed purchase would leave the client holding the membership while the record claims
    // it was never bought. Undoing a completed purchase is a REFUND — a different operation, in Payments.
    [Fact]
    public void Cancel_AfterCompletion_IsRefused()
    {
        var purchase = Requested();
        var membershipId = MembershipId.New();
        purchase.Complete(membershipId, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => purchase.Cancel("changed_mind", Now));
        Assert.Equal("membership.purchase_already_completed", ex.Message);
        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal(membershipId, purchase.MembershipId);
    }

    [Fact]
    public void Cancel_BlankReason_Throws()
    {
        Assert.Throws<ArgumentException>(() => Requested().Cancel("   ", Now));
    }

    // ── Terms carried into the membership ────────────────────────────────

    // The purchase must produce a window Membership.Create accepts, computed from the SNAPSHOT. Asserted by
    // handing its own output to the real factory rather than restating the rule.
    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    [InlineData(365)]
    public void ValidityWindowFrom_ProducesAWindowMembershipCreateAccepts(int days)
    {
        var purchase = MembershipPurchase.Request(Plan(days: days), Client, Now);
        var firstDay = new DateOnly(2026, 8, 10);
        var (from, until) = purchase.ValidityWindowFrom(firstDay);

        var membership = Membership.Create(
            Tenant, Client, purchase.PlanName, purchase.InitialVisits, from, until, purchase.IsUnlimited);

        Assert.Equal(firstDay, membership.ValidFromDate);
        Assert.True(membership.IsValidOn(firstDay));
        Assert.True(membership.IsValidOn(membership.ValidUntilDate));
        Assert.False(membership.IsValidOn(membership.ValidUntilDate.AddDays(1)));
    }

    // The plan and the purchase must never answer differently for the same terms — they share one
    // implementation (MembershipValidity) precisely so this cannot drift.
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(30)]
    [InlineData(365)]
    public void ValidityWindowFrom_AgreesWithThePlanItWasSnapshottedFrom(int days)
    {
        var plan = Plan(days: days);
        var purchase = MembershipPurchase.Request(plan, Client, Now);
        var firstDay = new DateOnly(2026, 8, 10);

        Assert.Equal(plan.ValidityWindowFrom(firstDay), purchase.ValidityWindowFrom(firstDay));
    }

    // ── Status enum is persisted by ordinal ──────────────────────────────

    // Inserting a value renumbers the ones after it and silently relabels stored rows — no exception, no
    // failing test, no migration to point at. This pins the numbers so a reorder fails HERE instead.
    [Fact]
    public void Status_OrdinalsAreStable()
    {
        Assert.Equal(1, (int)MembershipPurchaseStatus.Requested);
        Assert.Equal(2, (int)MembershipPurchaseStatus.Completed);
        Assert.Equal(3, (int)MembershipPurchaseStatus.Cancelled);
    }

    // ── #6770 ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Request_SnapshotsIndividualCoverage_AndLaterPlanEditsDoNotMoveIt(bool covers)
    {
        var plan = MembershipPlan.Create(Tenant, "8 занять", 8, false, 30, 120_000, covers ? PlanScope.Group | PlanScope.Individual : PlanScope.Group);

        var purchase = MembershipPurchase.Request(plan, Client, Now);
        plan.UpdateDetails("8 занять", 8, false, 30, 120_000, scope: covers ? PlanScope.Group : PlanScope.Group | PlanScope.Individual);

        Assert.Equal(covers, purchase.CoversIndividualSessions);
        Assert.Equal(covers, Assert.Single(purchase.DomainEvents.OfType<MembershipPurchaseRequested>()).CoversIndividualSessions);
    }

    // D52-X17a (#11261, layer 3) — a purchase the failed payment's lapse cancelled is reopened by «Зарахувати»; one cancelled any other way is not; a live one is left alone.
    [Fact]
    public void ReinstateAfterLateSettlement_ReopensAPurchaseTheFailedPaymentCancelled()
    {
        var purchase = Requested();
        purchase.Cancel("membership_purchase.payment_failed", Now);

        purchase.ReinstateAfterLateSettlement();

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        Assert.Null(purchase.CancellationReason);
        Assert.Null(purchase.CancelledAt);
    }

    [Fact]
    public void ReinstateAfterLateSettlement_RefusesAPurchaseCancelledAnyOtherWay()
    {
        var purchase = Requested();
        purchase.Cancel("membership_purchase.client_cancelled", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => purchase.ReinstateAfterLateSettlement());

        Assert.Equal("membership.purchase_not_cancelled_by_failed_payment", ex.Message);
        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
    }

    [Fact]
    public void ReinstateAfterLateSettlement_OnALivePurchase_IsSilent()
    {
        var purchase = Requested();

        purchase.ReinstateAfterLateSettlement();

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
    }

    [Fact]
    public void RecordTouches_KeepsBothTouches_AndIsRecordedOnce()
    {
        var first = AttributionInfo.Capture("link", "social", null, null, null, null);
        var last = AttributionInfo.Capture("ig", "paid", "syntez-2026-12", null, null, null);
        var purchase = Requested();

        purchase.RecordTouches(first, last);

        Assert.Equal(first, purchase.Attribution);
        Assert.Equal(last, purchase.LastTouch);
        Assert.Throws<InvalidOperationException>(() => purchase.RecordTouches(first, last));
    }
}
