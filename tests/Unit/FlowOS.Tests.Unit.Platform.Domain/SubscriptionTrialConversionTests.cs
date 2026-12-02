// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #11972 (owner choice 02.12, option 1) — a no-card trial can buy Pro while it runs, and the paid period starts where
// the trial ends, so no trial day is lost. Before this, Pro had to lapse before anything could be bought.
public sealed class SubscriptionTrialConversionTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Trial = TimeSpan.FromDays(14);
    private static readonly DateTimeOffset Midway = Start.AddDays(8);

    private static Subscription ARunningTrial() =>
        Subscription.StartTrial(SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Start, Trial);

    [Fact]
    public void ARunningNoCardTrial_CanBuy_AndKeepsItsTrialUntilTheCapture()
    {
        var sub = ARunningTrial();

        Assert.True(sub.CanBuyDuringTrial(Midway));
        sub.BeginTrialConversion(BillingPeriod.Year, Midway);

        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);
        Assert.True(sub.GrantsPro(Midway));
        Assert.Equal(BillingPeriod.Year, sub.Period);
        Assert.Equal(Start + Trial, sub.PaidPeriodStartsAt);
    }

    [Fact]
    public void ThePaidPeriod_StartsAtTheTrialEnd_NotAtTheCapture()
    {
        var sub = ARunningTrial();
        sub.BeginTrialConversion(BillingPeriod.Month, Midway);

        Assert.Equal(Start + Trial, sub.PaidPeriodStart(Midway));

        sub.Activate(Midway, sub.PaidPeriodStart(Midway).AddMonths(1));

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal((Start + Trial).AddMonths(1), sub.CurrentPeriodEndsAt);
        Assert.Null(sub.PaidPeriodStartsAt);
    }

    // A capture that lands after the trial already ended starts the period at the capture: a start in the past would
    // shorten the paid period the subject is charged for.
    [Fact]
    public void ACaptureAfterTheTrialEnded_StartsThePeriodAtTheCapture()
    {
        var sub = ARunningTrial();
        sub.BeginTrialConversion(BillingPeriod.Month, Midway);
        var late = Start + Trial + TimeSpan.FromHours(3);

        Assert.Equal(late, sub.PaidPeriodStart(late));
    }

    // Every purchase that is not a trial bought during the trial starts its paid period now — the one-day bridge trial
    // of a first purchase included, or every first buyer would get a free day.
    [Fact]
    public void WithoutATrialConversion_ThePaidPeriodStartsNow()
    {
        var sub = ARunningTrial();

        Assert.Null(sub.PaidPeriodStartsAt);
        Assert.Equal(Midway, sub.PaidPeriodStart(Midway));
    }

    [Fact]
    public void ACardedTrial_CannotBuyAgain_ItConvertsThroughTheScheduler()
    {
        var sub = ARunningTrial();
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Midway);

        Assert.False(sub.CanBuyDuringTrial(Midway));
        var ex = Assert.Throws<InvalidOperationException>(() => sub.BeginTrialConversion(BillingPeriod.Month, Midway));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void AnEndedTrial_CannotBuyDuringTheTrial()
    {
        var sub = ARunningTrial();

        Assert.False(sub.CanBuyDuringTrial(Start + Trial));
        Assert.Throws<InvalidOperationException>(() => sub.BeginTrialConversion(BillingPeriod.Month, Start + Trial));
    }

    [Fact]
    public void AnActiveSubscription_CannotBuyDuringATrial()
    {
        var sub = ARunningTrial();
        sub.Activate(Midway, Midway.AddMonths(1));

        Assert.False(sub.CanBuyDuringTrial(Midway));
    }

    // A conversion whose capture never completes must not carry its start into a later, unrelated purchase.
    [Fact]
    public void ATrialThatLapses_ForgetsThePlannedStart()
    {
        var sub = ARunningTrial();
        sub.BeginTrialConversion(BillingPeriod.Month, Midway);

        sub.ExpireTrial(Start + Trial);

        Assert.Null(sub.PaidPeriodStartsAt);
    }
}
