// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #11972 — the owner's rule of 02.12: «якщо Pro діє, його можна продовжити». A live trial (with or without a card) or a paid
// subscription can buy a period in advance; the new period starts where the current one ends, the next charge moves with
// it. The five rulings of the same day: no extension while PastDue, a scheduled cancellation is removed, a grant free for
// good is refused but a grant for a term may buy, an invoice keeps the time left.
public sealed class SubscriptionExtensionTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Trial = TimeSpan.FromDays(14);
    private static readonly DateTimeOffset Midway = Start.AddDays(8);
    private static readonly DunningPolicy Dunning = new(3, [TimeSpan.FromDays(1), TimeSpan.FromDays(3)]);

    private static Subscription ARunningTrial() =>
        Subscription.StartTrial(SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Start, Trial);

    private static Subscription AnActive(DateTimeOffset periodEnd)
    {
        var sub = ARunningTrial();
        sub.Activate(Start, periodEnd);
        return sub;
    }

    [Fact]
    public void ANoCardTrial_ExtendedDuringTheTrial_BecomesActive_FromTheTrialEnd()
    {
        var sub = ARunningTrial();

        Assert.True(sub.CanBuyDuringTrial(Midway));
        sub.BeginExtension(BillingPeriod.Year, Midway);
        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);
        Assert.Equal(BillingPeriod.Month, sub.Period); // nothing applied before the money arrives

        sub.CompleteExtension(Midway);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(BillingPeriod.Year, sub.Period);
        Assert.Equal((Start + Trial).AddMonths(12), sub.CurrentPeriodEndsAt);
        Assert.Equal(sub.CurrentPeriodEndsAt, sub.NextChargeAt);
        Assert.Null(sub.PendingExtensionPeriod);
    }

    [Fact]
    public void ACardedTrial_CanBeExtendedToo()
    {
        var sub = ARunningTrial();
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Midway);

        Assert.True(sub.CanExtend(Midway));
        sub.BeginExtension(BillingPeriod.Month, Midway);
        sub.CompleteExtension(Midway);

        Assert.Equal((Start + Trial).AddMonths(1), sub.CurrentPeriodEndsAt);
    }

    [Fact]
    public void AnActiveSubscription_IsExtendedFromItsCurrentEnd_AndTheNextChargeMoves()
    {
        var end = Start.AddMonths(1);
        var sub = AnActive(end);

        sub.BeginExtension(BillingPeriod.SixMonth, Midway);
        sub.CompleteExtension(Midway);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(end.AddMonths(6), sub.CurrentPeriodEndsAt);
        Assert.Equal(end.AddMonths(6), sub.NextChargeAt);
        Assert.Equal(BillingPeriod.SixMonth, sub.Period);
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionExtended x && x.CurrentPeriodEndsAt == end.AddMonths(6));
    }

    // If a renewal landed while the checkout was open, both periods are paid and both are kept: the extension adds to the
    // end as it is when the capture arrives, not as it was when the checkout opened.
    [Fact]
    public void ARenewalDuringTheCheckout_IsNotOverwritten_TheExtensionAddsToTheNewEnd()
    {
        var end = Start.AddMonths(1);
        var sub = AnActive(end);
        sub.BeginExtension(BillingPeriod.Month, Midway);
        sub.Renew(end, end.AddMonths(1), end.AddMonths(1));

        sub.CompleteExtension(end.AddDays(1));

        Assert.Equal(end.AddMonths(2), sub.CurrentPeriodEndsAt);
    }

    // Ruling 2: paying for a period removes a scheduled cancellation, and the next charge is armed again.
    [Fact]
    public void AnExtension_RemovesAScheduledCancellation()
    {
        var end = Start.AddMonths(1);
        var sub = AnActive(end);
        sub.ScheduleCancellation(Midway);
        Assert.True(sub.CancelRequested);

        sub.BeginExtension(BillingPeriod.Month, Midway);
        sub.CompleteExtension(Midway);

        Assert.False(sub.CancelRequested);
        Assert.Equal(end.AddMonths(1), sub.NextChargeAt);
    }

    // Ruling 1: PastDue pays its debt first; there is nothing to extend.
    [Fact]
    public void APastDueSubscription_CannotBeExtended()
    {
        var end = Start.AddMonths(1);
        var sub = AnActive(end);
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Start);
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, end);
        sub.RecordChargeFailure(end, Dunning);

        Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
        Assert.False(sub.CanExtend(end));
        Assert.Throws<InvalidOperationException>(() => sub.BeginExtension(BillingPeriod.Month, end));
    }

    // Ruling 3: free for good — nothing to extend; granted for a term — may buy, after the granted period.
    [Fact]
    public void AGrantFreeForGood_CannotBeExtended_AGrantForATermCan()
    {
        var forGood = Subscription.StartGranted(SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Start, "partner", null);
        var forATerm = Subscription.StartGranted(SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Start, "pilot", 2);

        Assert.False(forGood.CanExtend(Midway));
        Assert.True(forATerm.CanExtend(Midway));

        forATerm.BeginExtension(BillingPeriod.Month, Midway);
        forATerm.CompleteExtension(Midway);

        Assert.Equal(Start.AddMonths(2), forATerm.CurrentPeriodEndsAt);
    }

    [Fact]
    public void AChargeInFlight_BlocksAnExtension()
    {
        var end = Start.AddMonths(1);
        var sub = AnActive(end);
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Start);
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, end);

        Assert.False(sub.CanExtend(end));
    }

    [Fact]
    public void AnEndedTrial_CannotBeExtended()
    {
        var sub = ARunningTrial();

        Assert.False(sub.CanExtend(Start + Trial + TimeSpan.FromSeconds(1)));
    }

    // Ruling 4: an invoice settled for a live subscription starts after the time already held, not today.
    [Fact]
    public void NextPeriodStart_IsTheCurrentEnd_WhileItIsAhead_ElseNow()
    {
        var trial = ARunningTrial();
        Assert.Equal(Start + Trial, trial.NextPeriodStart(Midway));
        Assert.Equal(Start + Trial + TimeSpan.FromHours(1), trial.NextPeriodStart(Start + Trial + TimeSpan.FromHours(1)));

        var end = Start.AddMonths(1);
        Assert.Equal(end, AnActive(end).NextPeriodStart(Midway));
    }

    // A trial whose extension never completed must not carry the chosen period into a later, unrelated purchase.
    [Fact]
    public void ATrialThatLapses_ForgetsThePendingPeriod()
    {
        var sub = ARunningTrial();
        sub.BeginExtension(BillingPeriod.Year, Midway);

        sub.ExpireTrial(Start + Trial);

        Assert.Null(sub.PendingExtensionPeriod);
        Assert.Equal(BillingPeriod.Month, sub.Period);
    }
}
