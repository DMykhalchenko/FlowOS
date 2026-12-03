// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #12071 — an operator's dunning hold belongs to one case of non-payment and ends with it, so a row that is Active again is due for its
// next charge (the charge sweep skips held rows).
public sealed class SubscriptionDunningHoldEndsWithTheCaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset PeriodEnd = Now.AddDays(30);
    private static readonly DunningPolicy Dunning = new(3, [TimeSpan.FromDays(1), TimeSpan.FromDays(3)]);

    private static Subscription Held()
    {
        var sub = Subscription.StartTrial(SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-14), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now.AddDays(-1));
        sub.Activate(Now, PeriodEnd);
        sub.RecordChargeFailure(PeriodEnd, Dunning);
        sub.StopDunning(PeriodEnd.AddHours(1));
        Assert.NotNull(sub.DunningHeldAt);
        return sub;
    }

    [Fact]
    public void ThePaymentThatSettlesTheCase_EndsTheHold()
    {
        var sub = Held();

        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, PeriodEnd.AddHours(2));
        sub.Renew(PeriodEnd.AddHours(3), PeriodEnd.AddDays(30), PeriodEnd.AddDays(30));

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.DunningHeldAt);
    }

    [Fact]
    public void ACancellation_EndsTheHold_AndTheResubscriptionIsDueAgain()
    {
        var sub = Held();

        sub.Cancel(PeriodEnd.AddDays(1));
        Assert.Null(sub.DunningHeldAt);

        sub.BeginResubscription(BillingPeriod.Month, PeriodEnd.AddDays(2));
        sub.Activate(PeriodEnd.AddDays(2), PeriodEnd.AddDays(32));

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.DunningHeldAt);
        Assert.Equal(PeriodEnd.AddDays(32), sub.NextChargeAt);
    }

    [Fact]
    public void AnOperatorGrant_EndsTheHold()
    {
        var sub = Held();

        sub.GrantByOperator(PeriodEnd.AddDays(1), "goodwill", validForPeriods: 1);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.DunningHeldAt);
    }

    // The hold is still the operator's while the case is open: nothing but RestartDunning or the case's end lifts it.
    [Fact]
    public void WhileTheCaseIsOpen_TheHoldStays()
    {
        var sub = Held();

        sub.GrantGrace(3, PeriodEnd.AddDays(1));

        Assert.NotNull(sub.DunningHeldAt);
    }
}
