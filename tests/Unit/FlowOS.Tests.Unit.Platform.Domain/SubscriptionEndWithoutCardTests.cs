// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #12093 / DEC-429 — a paid period whose card can no longer be charged ends at the period's end the way a trial without a card ends:
// Suspended, nothing charged, data kept, no extra grace.
public sealed class SubscriptionEndWithoutCardTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset PeriodEnd = Now.AddDays(30);
    private static readonly DunningPolicy Dunning = new(3, [TimeSpan.FromDays(1), TimeSpan.FromDays(3)]);

    private static Subscription Active()
    {
        var sub = Subscription.StartTrial(SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-14), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now.AddDays(-1));
        sub.Activate(Now, PeriodEnd);
        sub.ClearDomainEvents();
        return sub;
    }

    [Fact]
    public void AtThePeriodsEnd_ProEnds_NothingIsDue_AndItSaysSo()
    {
        var sub = Active();

        sub.EndWithoutCard(PeriodEnd);

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.False(sub.GrantsPro(PeriodEnd));
        Assert.Null(sub.NextChargeAt);
        var ended = Assert.IsType<SubscriptionEndedWithoutCard>(Assert.Single(sub.DomainEvents));
        Assert.Equal(PeriodEnd, ended.At);
    }

    // The period already paid is kept: before its end nothing changes.
    [Fact]
    public void BeforeThePeriodsEnd_IsRefused_AndProStays()
    {
        var sub = Active();

        var ex = Assert.Throws<InvalidOperationException>(() => sub.EndWithoutCard(PeriodEnd.AddMinutes(-1)));

        Assert.Equal("platform.subscription.period_not_ended", ex.Message);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Empty(sub.DomainEvents);
    }

    // A subscription already in dunning has no paid time left: it ends at once, with no further retries.
    [Fact]
    public void APastDueSubscription_EndsAtOnce()
    {
        var sub = Active();
        sub.RecordChargeFailure(PeriodEnd, Dunning);

        sub.EndWithoutCard(PeriodEnd.AddDays(1));

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.Null(sub.NextChargeAt);
    }

    [Fact]
    public void AFullComp_NeverNeedsACard_AndIsRefused()
    {
        var sub = Active();
        sub.GrantDiscount(100, "related party", validForPeriods: null, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.EndWithoutCard(PeriodEnd));

        Assert.Equal("platform.subscription.comped_subscription_no_charge", ex.Message);
    }

    [Fact]
    public void WhileAChargeIsInFlight_IsRefused()
    {
        var sub = Active();
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, PeriodEnd);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.EndWithoutCard(PeriodEnd));

        Assert.Equal("platform.subscription.charge_already_in_flight", ex.Message);
    }

    // A new card and a purchase bring Pro back through the ordinary door (BeginResubscription → capture → Activate), as after a lapsed trial.
    [Fact]
    public void AnEndedSubscription_CanBeBoughtAgain()
    {
        var sub = Active();
        sub.EndWithoutCard(PeriodEnd);

        sub.BeginResubscription(BillingPeriod.Month, PeriodEnd.AddDays(2));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), PeriodEnd.AddDays(2));
        sub.Activate(PeriodEnd.AddDays(2), PeriodEnd.AddDays(32));

        Assert.True(sub.GrantsPro(PeriodEnd.AddDays(3)));
    }

    // #12093 layer 2 — the date the space is told about, before the sweep ends anything.
    [Fact]
    public void ACardThatCannotBeCharged_NamesThePeriodsEnd()
        => Assert.Equal(PeriodEnd, Active().EndsForLackOfCardAt(cardChargeable: false, Now.AddDays(1)));

    [Fact]
    public void AChargeableCard_NamesNoEnd()
        => Assert.Null(Active().EndsForLackOfCardAt(cardChargeable: true, Now.AddDays(1)));

    [Fact]
    public void ATrialWhoseCardIsGone_NamesTheTrialsEnd()
    {
        var sub = Subscription.StartTrial(SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now);

        Assert.Equal(Now.AddDays(14), sub.EndsForLackOfCardAt(cardChargeable: false, Now.AddDays(1)));
    }

    // A subscription that never had a card (a trial before buying, an operator's grant) is not «a card that is gone».
    [Fact]
    public void WithoutAnyCardOnRecord_NamesNoEnd()
    {
        var sub = Subscription.StartTrial(SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));

        Assert.Null(sub.EndsForLackOfCardAt(cardChargeable: false, Now.AddDays(1)));
    }

    // Leaving is already the subject's own choice, and a full comp never needs a card.
    [Fact]
    public void AScheduledCancellationOrAFullComp_NamesNoEnd()
    {
        var leaving = Active();
        leaving.ScheduleCancellation(Now.AddDays(1));
        var comped = Active();
        comped.GrantDiscount(100, "related party", validForPeriods: null, Now);

        Assert.Null(leaving.EndsForLackOfCardAt(cardChargeable: false, Now.AddDays(2)));
        Assert.Null(comped.EndsForLackOfCardAt(cardChargeable: false, Now.AddDays(2)));
    }

    // Past the end, and in dunning, there is no date left to act before.
    [Fact]
    public void OncePaidTimeIsOver_NamesNoEnd()
    {
        var pastDue = Active();
        pastDue.RecordChargeFailure(PeriodEnd, Dunning);

        Assert.Null(Active().EndsForLackOfCardAt(cardChargeable: false, PeriodEnd));
        Assert.Null(pastDue.EndsForLackOfCardAt(cardChargeable: false, PeriodEnd.AddDays(1)));
    }
}
