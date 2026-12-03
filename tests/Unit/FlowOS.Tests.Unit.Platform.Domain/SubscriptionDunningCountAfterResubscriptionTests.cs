// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #12072 — a subject suspended by exhausted dunning who buys again starts with no failed attempts: the first failed renewal afterwards is
// attempt 1, PastDue with the +1d retry (owner ruling 2026-07-22), not an immediate suspension.
public sealed class SubscriptionDunningCountAfterResubscriptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly DunningPolicy Dunning = new(3, [TimeSpan.FromDays(1), TimeSpan.FromDays(3)]);

    private static Subscription SuspendedByDunning()
    {
        var sub = Subscription.StartTrial(SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-14), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now.AddDays(-1));
        sub.Activate(Now, Now.AddDays(30));
        sub.RecordChargeFailure(Now.AddDays(30), Dunning);
        sub.RecordChargeFailure(Now.AddDays(31), Dunning);
        sub.RecordChargeFailure(Now.AddDays(34), Dunning);
        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.Equal(3, sub.DunningAttempt);
        return sub;
    }

    [Fact]
    public void AResubscription_StartsWithNoFailedAttempts()
    {
        var sub = SuspendedByDunning();

        sub.BeginResubscription(BillingPeriod.Month, Now.AddDays(40));

        Assert.Equal(0, sub.DunningAttempt);
    }

    [Fact]
    public void AfterTheResubscribedCapture_TheFirstFailedRenewal_IsAttemptOne_AndPastDue()
    {
        var sub = SuspendedByDunning();
        sub.BeginResubscription(BillingPeriod.Month, Now.AddDays(40));
        sub.Activate(Now.AddDays(40), Now.AddDays(70));
        sub.ClearDomainEvents();

        sub.RecordChargeFailure(Now.AddDays(70), Dunning);

        Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
        Assert.Equal(1, Assert.Single(sub.DomainEvents.OfType<SubscriptionChargeFailed>()).DunningAttempt);
        Assert.Equal(Now.AddDays(71), sub.NextChargeAt);
    }

    // A past-due subject that pays through a capture (Activate, not Renew) also leaves its count behind.
    [Fact]
    public void ACaptureThatSettlesAPastDueRow_ResetsTheCount()
    {
        var sub = Subscription.StartTrial(SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-14), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now.AddDays(-1));
        sub.Activate(Now, Now.AddDays(30));
        sub.RecordChargeFailure(Now.AddDays(30), Dunning);

        sub.Activate(Now.AddDays(30).AddHours(5), Now.AddDays(60));

        Assert.Equal(0, sub.DunningAttempt);
    }
}
