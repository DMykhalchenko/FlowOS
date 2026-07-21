using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class SubscriptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Trial = TimeSpan.FromDays(14);

    private static SubscriptionSubject AStudio() => SubscriptionSubject.Studio(TenantId.New());
    private static SubscriptionSubject APractitioner() => SubscriptionSubject.Practitioner(PlatformActorId.New());

    [Fact]
    public void Studio_And_Practitioner_Subjects_Carry_A_Kind_And_The_Identity_Guid()
    {
        var tenant = TenantId.New();
        var actor = PlatformActorId.New();

        var studio = SubscriptionSubject.Studio(tenant);
        var practitioner = SubscriptionSubject.Practitioner(actor);

        Assert.Equal(SubscriptionSubjectKind.Studio, studio.Kind);
        Assert.Equal(tenant.Value, studio.Id);
        Assert.Equal(SubscriptionSubjectKind.Practitioner, practitioner.Kind);
        Assert.Equal(actor.Value, practitioner.Id);
    }

    [Fact]
    public void StartTrial_Begins_Trialing_GrantsPro_And_RaisesEvent()
    {
        var subject = APractitioner();

        var sub = Subscription.StartTrial(subject, SubscriptionPlan.Pro, Now, Trial);

        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);
        Assert.Equal(Now + Trial, sub.TrialEndsAt);
        Assert.True(sub.GrantsPro(Now));
        var e = Assert.Single(sub.DomainEvents);
        var started = Assert.IsType<SubscriptionTrialStarted>(e);
        Assert.Equal(subject, started.Subject);
    }

    [Fact]
    public void StartTrial_WithNonPositiveLength_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, TimeSpan.Zero));
        Assert.Equal("platform.subscription.trial_length_invalid", ex.Message);
    }

    [Fact]
    public void A_Trial_That_Has_Elapsed_No_Longer_GrantsPro()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);

        Assert.True(sub.GrantsPro(Now + Trial));                 // the last instant still counts
        Assert.False(sub.GrantsPro(Now + Trial + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Activate_From_Trialing_Goes_Active_Clears_Trial_And_GrantsPro_Beyond_TrialEnd()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        var periodEnd = Now + TimeSpan.FromDays(30);

        sub.Activate(Now + TimeSpan.FromDays(1), periodEnd);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.TrialEndsAt);
        Assert.Equal(periodEnd, sub.CurrentPeriodEndsAt);
        Assert.True(sub.GrantsPro(Now + Trial + TimeSpan.FromDays(5))); // no longer bounded by the trial
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionActivated);
    }

    [Fact]
    public void Activating_An_AlreadyActive_Subscription_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));

        var ex = Assert.Throws<InvalidOperationException>(() => sub.Activate(Now, Now + TimeSpan.FromDays(60)));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void MarkPastDue_From_Active_Keeps_Pro_During_The_Grace()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));

        sub.MarkPastDue(Now + TimeSpan.FromDays(30));

        Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
        Assert.True(sub.GrantsPro(Now + TimeSpan.FromDays(31))); // grace = still access (billing-ux)
    }

    [Fact]
    public void MarkPastDue_From_NonActive_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.MarkPastDue(Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void Suspend_From_PastDue_Ends_Pro()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.MarkPastDue(Now + TimeSpan.FromDays(30));

        sub.Suspend(Now + TimeSpan.FromDays(37));

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.False(sub.GrantsPro(Now + TimeSpan.FromDays(37)));
    }

    [Fact]
    public void Suspend_From_Trialing_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.Suspend(Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void Cancel_Ends_Pro_And_Records_When()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));

        sub.Cancel(Now + TimeSpan.FromDays(10));

        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(Now + TimeSpan.FromDays(10), sub.CancelledAt);
        Assert.False(sub.GrantsPro(Now + TimeSpan.FromDays(10)));
    }

    [Fact]
    public void Cancelling_An_AlreadyCancelled_Subscription_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        sub.Cancel(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.Cancel(Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void A_Cancelled_Subject_Can_Resubscribe_By_Activating()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        sub.Cancel(Now);

        sub.Activate(Now + TimeSpan.FromDays(3), Now + TimeSpan.FromDays(33));

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.CancelledAt);
        Assert.True(sub.GrantsPro(Now + TimeSpan.FromDays(3)));
    }

    // #3180 — the trial-lapse transition #3178 named but did not have.
    [Fact]
    public void ExpireTrial_AfterTheTrialEnds_LapsesToSuspended_NotCancelled()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        var afterTrial = Now + Trial + TimeSpan.FromMinutes(1);

        sub.ExpireTrial(afterTrial);

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.Null(sub.TrialEndsAt);
        Assert.False(sub.GrantsPro(afterTrial));
        Assert.IsType<SubscriptionTrialExpired>(sub.DomainEvents.Last());
    }

    [Fact]
    public void ExpireTrial_BeforeTheTrialEnds_Throws_SoAMisscheduledCallCannotSuspendAValidTrial()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ExpireTrial(Now + TimeSpan.FromDays(1)));
        Assert.Equal("platform.subscription.trial_not_ended", ex.Message);
        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);
    }

    [Fact]
    public void ExpireTrial_OnANonTrialingSubscription_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ExpireTrial(Now + Trial + TimeSpan.FromDays(1)));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    // #3180 — a successful recurring charge advances the paid period, arms the next charge, clears dunning.
    [Fact]
    public void Renew_AdvancesThePeriod_ArmsNextCharge_AndClearsDunning()
    {
        var sub = Subscription.StartTrial(APractitioner(), SubscriptionPlan.Pro, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.RecordChargeFailure(Now + TimeSpan.FromDays(30), maxAttempts: 3); // → PastDue, attempt 1

        var renewAt = Now + TimeSpan.FromDays(31);
        sub.Renew(renewAt, currentPeriodEndsAt: renewAt + TimeSpan.FromDays(30), nextChargeAt: renewAt + TimeSpan.FromDays(30));

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(renewAt + TimeSpan.FromDays(30), sub.CurrentPeriodEndsAt);
        Assert.Equal(renewAt + TimeSpan.FromDays(30), sub.NextChargeAt);
        Assert.Equal(0, sub.DunningAttempt);
        Assert.IsType<SubscriptionRenewed>(sub.DomainEvents.Last());
    }

    [Fact]
    public void Renew_OnATrial_Throws_ItIsNotTheConvertPath()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.Renew(Now, Now + TimeSpan.FromDays(30), Now + TimeSpan.FromDays(30)));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    // #3180 — dunning: the first failure enters the PastDue grace (Pro kept); the limit-th failure suspends.
    [Fact]
    public void RecordChargeFailure_FirstFailure_EntersPastDueGrace_AndKeepsPro()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);

        sub.RecordChargeFailure(at, maxAttempts: 3);

        Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
        Assert.Equal(1, sub.DunningAttempt);
        Assert.True(sub.GrantsPro(at)); // grace — access preserved
        // The failure raises BOTH facts: the charge failed (with the attempt count) AND the status moved
        // to PastDue (RecordChargeFailure reuses MarkPastDue). A consumer can react to either.
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionChargeFailed { DunningAttempt: 1 });
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionMarkedPastDue);
    }

    [Fact]
    public void RecordChargeFailure_ReachingTheLimit_Suspends_AndDropsPro()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);

        sub.RecordChargeFailure(at, maxAttempts: 3);                         // 1 → PastDue
        sub.RecordChargeFailure(at + TimeSpan.FromDays(1), maxAttempts: 3);  // 2 → PastDue
        sub.RecordChargeFailure(at + TimeSpan.FromDays(3), maxAttempts: 3);  // 3 → Suspend

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.Equal(3, sub.DunningAttempt);
        Assert.False(sub.GrantsPro(at + TimeSpan.FromDays(3)));
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionSuspended);
    }

    [Fact]
    public void RecordChargeFailure_WithANonPositiveLimit_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RecordChargeFailure(at, maxAttempts: 0));
        Assert.Equal("platform.subscription.dunning_limit_invalid", ex.Message);
    }

    [Fact]
    public void RecordChargeFailure_OnATrial_Throws_ATrialDoesNotDun()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RecordChargeFailure(Now, maxAttempts: 3));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    // #3180b — the convert-CTA attaches the card-on-file near the end of a no-card trial.
    [Fact]
    public void AttachPaymentMethod_RecordsTheCard_AndRaisesAnEvent()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        var methodId = BillingPaymentMethodId.New();

        sub.AttachPaymentMethod(methodId, Now + TimeSpan.FromDays(13));

        Assert.Equal(methodId, sub.PaymentMethodId);
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionPaymentMethodAttached a && a.MethodId == methodId);
    }

    [Fact]
    public void AttachPaymentMethod_OnACancelledSubscription_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, Now, Trial);
        sub.Cancel(Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }
}
