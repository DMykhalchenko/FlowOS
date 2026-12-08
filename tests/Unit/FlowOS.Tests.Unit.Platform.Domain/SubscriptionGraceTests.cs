// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// DEC-320 (D37-K-S1) — one «відстрочка» per case of non-payment: PastDue or a billing suspension, 1-7 days, never for an operator's own
// suspension, never twice in a case; while it runs a Suspended row grants Pro again.
public sealed class SubscriptionGraceTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static Subscription Active()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-40), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now.AddDays(-40));
        sub.Activate(Now.AddDays(-35), Now.AddDays(-5));
        return sub;
    }

    private static Subscription PastDue()
    {
        var sub = Active();
        sub.MarkPastDue(Now.AddDays(-4));
        return sub;
    }

    private static Subscription SuspendedForNonPayment()
    {
        var sub = PastDue();
        sub.Suspend(Now.AddDays(-1));
        return sub;
    }

    [Fact]
    public void GrantGrace_OnAPastDueRow_SetsTheDate_AndRaisesTheEvent()
    {
        var sub = PastDue();
        sub.ClearDomainEvents();

        sub.GrantGrace(7, Now);

        Assert.Equal(Now.AddDays(7), sub.GraceUntil);
        var raised = Assert.IsType<SubscriptionGraceGranted>(Assert.Single(sub.DomainEvents));
        Assert.Equal(7, raised.Days);
        Assert.Equal(Now.AddDays(7), raised.GraceUntil);
    }

    [Fact]
    public void GrantGrace_OnAPastDueRow_MakesTheNextRetryWaitForTheEndOfTheGrace()
    {
        var sub = PastDue();

        sub.GrantGrace(7, Now);

        Assert.True(sub.NextChargeAt >= Now.AddDays(7));
    }

    [Fact]
    public void GrantGrace_OnABillingSuspension_GivesProBackUntilTheDateAndNotAfter()
    {
        var sub = SuspendedForNonPayment();
        Assert.False(sub.GrantsPro(Now));

        sub.GrantGrace(3, Now);

        Assert.True(sub.GrantsPro(Now.AddDays(2)));
        Assert.False(sub.GrantsPro(Now.AddDays(3).AddMinutes(1)));
    }

    [Fact]
    public void GrantGrace_ASecondTimeInTheSameCase_IsRefused()
    {
        var sub = PastDue();
        sub.GrantGrace(2, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.GrantGrace(2, Now.AddDays(1)));

        Assert.Equal("platform.subscription.grace_already_granted", ex.Message);
    }

    [Fact]
    public void GrantGrace_ASecondTime_AfterTheCaseLapsedToSuspended_IsStillTheSameCase()
    {
        var sub = PastDue();
        sub.GrantGrace(2, Now);
        sub.Suspend(Now.AddDays(2));

        var ex = Assert.Throws<InvalidOperationException>(() => sub.GrantGrace(2, Now.AddDays(3)));

        Assert.Equal("platform.subscription.grace_already_granted", ex.Message);
    }

    [Fact]
    public void GrantGrace_AfterAPaymentRecoveredTheRowAndItFailedAgain_IsANewCaseAndAllowed()
    {
        var sub = PastDue();
        sub.GrantGrace(2, Now);
        sub.Renew(Now.AddDays(1), Now.AddDays(31), Now.AddDays(31));
        sub.MarkPastDue(Now.AddDays(32));

        sub.GrantGrace(5, Now.AddDays(32));

        Assert.Equal(Now.AddDays(37), sub.GraceUntil);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(-1)]
    public void GrantGrace_WithDaysOutsideOneToSeven_IsRefused(int days)
    {
        var sub = PastDue();

        var ex = Assert.Throws<InvalidOperationException>(() => sub.GrantGrace(days, Now));

        Assert.Equal("platform.subscription.grace_days_invalid", ex.Message);
        Assert.Null(sub.GraceUntil);
    }

    [Fact]
    public void GrantGrace_OnAnOperatorsOwnSuspension_IsRefused_AndGrantsNoPro()
    {
        var sub = Active();
        sub.SuspendByOperator(Now.AddDays(-1));

        var ex = Assert.Throws<InvalidOperationException>(() => sub.GrantGrace(3, Now));

        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
        Assert.False(sub.GrantsPro(Now));
    }

    [Fact]
    public void GrantGrace_OnAnActiveOrCancelledRow_IsRefused()
    {
        Assert.Throws<InvalidOperationException>(() => Active().GrantGrace(3, Now));

        var cancelled = Active();
        cancelled.Cancel(Now);
        Assert.Throws<InvalidOperationException>(() => cancelled.GrantGrace(3, Now));
    }

    // #7583 — the date the space is shown: only while the grace runs, in either state of the case.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RunningGraceUntil_IsTheDate_UntilItPasses(bool suspended)
    {
        var sub = suspended ? SuspendedForNonPayment() : PastDue();
        Assert.Null(sub.RunningGraceUntil(Now));

        sub.GrantGrace(3, Now);

        Assert.Equal(Now.AddDays(3), sub.RunningGraceUntil(Now.AddDays(3)));
        Assert.Null(sub.RunningGraceUntil(Now.AddDays(3).AddMinutes(1)));
    }

    [Fact]
    public void RunningGraceUntil_IsNothing_OnceAPaymentRecoveredTheRow_OrTheOperatorSuspendedIt()
    {
        var recovered = PastDue();
        recovered.GrantGrace(7, Now);
        recovered.Renew(Now.AddDays(1), Now.AddDays(31), Now.AddDays(31));

        var stopped = PastDue();
        stopped.GrantGrace(7, Now);
        stopped.SuspendByOperator(Now.AddDays(1));

        Assert.Null(recovered.RunningGraceUntil(Now.AddDays(2)));
        Assert.Null(stopped.RunningGraceUntil(Now.AddDays(2)));
    }

    [Fact]
    public void AnOperatorSuspension_IsNotLiftedByActivationOrResubscription()
    {
        var sub = Active();
        sub.SuspendByOperator(Now.AddDays(-1));

        var activate = Assert.Throws<InvalidOperationException>(() => sub.Activate(Now, Now.AddMonths(1)));
        var resubscribe = Assert.Throws<InvalidOperationException>(() => sub.BeginResubscription(BillingPeriod.Month, Now));

        Assert.Equal("platform.subscription.suspended_by_operator", activate.Message);
        Assert.Equal("platform.subscription.suspended_by_operator", resubscribe.Message);
        Assert.True(sub.SuspendedByOperator);
        Assert.False(sub.GrantsPro(Now));
    }

    [Fact]
    public void AnOperatorSuspensionThatIsThenGranted_ForgetsTheMarkerAndTheCase()
    {
        var sub = Active();
        sub.SuspendByOperator(Now.AddDays(-1));

        sub.GrantByOperator(Now, "A comp for a partner studio", null);

        Assert.False(sub.SuspendedByOperator);
        Assert.Null(sub.GraceUntil);
    }
}
