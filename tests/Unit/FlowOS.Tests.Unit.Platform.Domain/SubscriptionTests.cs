using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class SubscriptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Trial = TimeSpan.FromDays(14);
    // Owner-ruled dunning (#3212): retry +1d then +3d, suspend on the 3rd failure.
    private static readonly DunningPolicy Dunning = new(3, [TimeSpan.FromDays(1), TimeSpan.FromDays(3)]);

    private static SubscriptionSubject AStudio() => SubscriptionSubject.Studio(TenantId.New());
    private static SubscriptionSubject APractitioner() => SubscriptionSubject.Practitioner(PlatformActorId.New());

    private static Subscription WithCard()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now);
        return sub;
    }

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

        var sub = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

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
            () => Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.Zero));
        Assert.Equal("platform.subscription.trial_length_invalid", ex.Message);
    }

    [Fact]
    public void A_Trial_That_Has_Elapsed_No_Longer_GrantsPro()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        Assert.True(sub.GrantsPro(Now + Trial));                 // the last instant still counts
        Assert.False(sub.GrantsPro(Now + Trial + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Activate_From_Trialing_Goes_Active_Clears_Trial_And_GrantsPro_Beyond_TrialEnd()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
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
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));

        var ex = Assert.Throws<InvalidOperationException>(() => sub.Activate(Now, Now + TimeSpan.FromDays(60)));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void MarkPastDue_From_Active_Keeps_Pro_During_The_Grace()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));

        sub.MarkPastDue(Now + TimeSpan.FromDays(30));

        Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
        Assert.True(sub.GrantsPro(Now + TimeSpan.FromDays(31))); // grace = still access (billing-ux)
    }

    [Fact]
    public void MarkPastDue_From_NonActive_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.MarkPastDue(Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void Suspend_From_PastDue_Ends_Pro()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.MarkPastDue(Now + TimeSpan.FromDays(30));

        sub.Suspend(Now + TimeSpan.FromDays(37));

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.False(sub.GrantsPro(Now + TimeSpan.FromDays(37)));
    }

    [Fact]
    public void Suspend_From_Trialing_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.Suspend(Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void Cancel_Ends_Pro_And_Records_When()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));

        sub.Cancel(Now + TimeSpan.FromDays(10));

        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.Equal(Now + TimeSpan.FromDays(10), sub.CancelledAt);
        Assert.False(sub.GrantsPro(Now + TimeSpan.FromDays(10)));
    }

    [Fact]
    public void Cancelling_An_AlreadyCancelled_Subscription_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Cancel(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.Cancel(Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void A_Cancelled_Subject_Can_Resubscribe_By_Activating()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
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
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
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
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ExpireTrial(Now + TimeSpan.FromDays(1)));
        Assert.Equal("platform.subscription.trial_not_ended", ex.Message);
        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);
    }

    [Fact]
    public void ExpireTrial_OnANonTrialingSubscription_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ExpireTrial(Now + Trial + TimeSpan.FromDays(1)));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    // #5985/DEC-140 item 4 — an operator, in the subject's favour, extends a trial once.
    [Fact]
    public void ExtendTrial_OnATrialingSubscription_PushesTrialEndsAt_AndRaisesEvent()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var originalEnd = sub.TrialEndsAt!.Value;

        sub.ExtendTrial(7, Now);

        Assert.Equal(originalEnd.AddDays(7), sub.TrialEndsAt);
        Assert.True(sub.TrialExtended);
        var e = Assert.IsType<SubscriptionTrialExtended>(sub.DomainEvents.Last());
        Assert.Equal(7, e.Days);
        Assert.Equal(sub.TrialEndsAt, e.NewTrialEndsAt);
    }

    [Fact]
    public void ExtendTrial_CalledTwice_Throws_TheDECAllowsExactlyOnce()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.ExtendTrial(7, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ExtendTrial(3, Now));
        Assert.Equal("platform.subscription.trial_already_extended", ex.Message);
    }

    // #12405 — an extension under a pending first charge would move TrialEndsAt past "now", and the charge's failure
    // (ExpireTrial) would then throw trial_not_ended on every retry and leave the marker for good.
    [Fact]
    public void ExtendTrial_WhileTheFirstChargeIsInFlight_Throws_AndTheFailureStillApplies()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now);
        var due = Now + Trial;
        sub.BeginCharge("order-1", BillingChargePurpose.Conversion, due);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ExtendTrial(7, due));

        Assert.Equal("platform.subscription.charge_already_in_flight", ex.Message);
        Assert.False(sub.TrialExtended);
        sub.ExpireTrial(due);
        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.Null(sub.ChargeInitiatedAt);
    }

    [Fact]
    public void ExtendTrial_OnANonTrialingSubscription_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ExtendTrial(7, Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(-1)]
    public void ExtendTrial_OutsideOneToFourteenDays_Throws_TheDECCapsAtAStandardTrialsLength(int days)
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ExtendTrial(days, Now));
        Assert.Equal("platform.subscription.trial_extension_days_invalid", ex.Message);
    }

    // #3180 — a successful recurring charge advances the paid period, arms the next charge, clears dunning.
    [Fact]
    public void Renew_AdvancesThePeriod_ArmsNextCharge_AndClearsDunning()
    {
        var sub = Subscription.StartTrial(APractitioner(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.RecordChargeFailure(Now + TimeSpan.FromDays(30), Dunning); // → PastDue, attempt 1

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
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.Renew(Now, Now + TimeSpan.FromDays(30), Now + TimeSpan.FromDays(30)));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    // #3180 — dunning: the first failure enters the PastDue grace (Pro kept); the limit-th failure suspends.
    [Fact]
    public void RecordChargeFailure_FirstFailure_EntersPastDueGrace_AndKeepsPro()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);

        sub.RecordChargeFailure(at, Dunning);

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
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);

        sub.RecordChargeFailure(at, Dunning);                         // 1 → PastDue
        sub.RecordChargeFailure(at + TimeSpan.FromDays(1), Dunning);  // 2 → PastDue
        sub.RecordChargeFailure(at + TimeSpan.FromDays(3), Dunning);  // 3 → Suspend

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.Equal(3, sub.DunningAttempt);
        Assert.False(sub.GrantsPro(at + TimeSpan.FromDays(3)));
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionSuspended);
    }

    [Fact]
    public void RecordChargeFailure_WithANonPositiveLimit_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RecordChargeFailure(at, new DunningPolicy(0, [])));
        Assert.Equal("platform.subscription.dunning_schedule_invalid", ex.Message);
    }

    // #3212 — RetryDelays must cover every non-suspending failure (MaxAttempts-1), else arming would index
    // out of range. A too-short schedule is refused up front, not discovered mid-dunning.
    [Fact]
    public void RecordChargeFailure_WithTooFewRetryDelays_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.RecordChargeFailure(at, new DunningPolicy(3, [TimeSpan.FromDays(1)]))); // needs 2 delays
        Assert.Equal("platform.subscription.dunning_schedule_invalid", ex.Message);
    }

    [Fact]
    public void RecordChargeFailure_OnATrial_Throws_ATrialDoesNotDun()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RecordChargeFailure(Now, Dunning));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    // #5985/DEC-140 — an operator brings the next retry forward instead of waiting for the policy's delay.
    [Fact]
    public void RequestImmediateChargeRetry_OnPastDue_ArmsNextChargeAtNow_AndRaisesEvent()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.RecordChargeFailure(at, Dunning); // → PastDue, next charge armed 1 day out

        var retryAt = at + TimeSpan.FromHours(1);
        sub.RequestImmediateChargeRetry(retryAt);

        Assert.Equal(retryAt, sub.NextChargeAt);
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionChargeRetryRequested);
    }

    [Fact]
    public void RequestImmediateChargeRetry_WithAChargeAlreadyInFlight_Throws()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.RecordChargeFailure(at, Dunning);
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, at);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RequestImmediateChargeRetry(at));
        Assert.Equal("platform.subscription.charge_already_in_flight", ex.Message);
    }

    [Fact]
    public void RequestImmediateChargeRetry_OnATrialingSubscription_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RequestImmediateChargeRetry(Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void RequestImmediateChargeRetry_WhileDunningIsHeld_Throws()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.RecordChargeFailure(at, Dunning);
        sub.StopDunning(at);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RequestImmediateChargeRetry(at));
        Assert.Equal("platform.subscription.dunning_held", ex.Message);
    }

    // #5985/DEC-140 item 5 — a reversible hold on the automatic retry schedule.
    [Fact]
    public void StopDunning_OnPastDue_HoldsWithoutTouchingNextChargeAt()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.RecordChargeFailure(at, Dunning);
        var armedNextCharge = sub.NextChargeAt;

        sub.StopDunning(at);

        Assert.Equal(armedNextCharge, sub.NextChargeAt); // untouched — StopDunning's own contract
        Assert.NotNull(sub.DunningHeldAt);
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionDunningStopped);
    }

    [Fact]
    public void StopDunning_OnANonPastDueSubscription_Throws()
    {
        var sub = WithCard();
        sub.Activate(Now, Now + TimeSpan.FromDays(30));

        var ex = Assert.Throws<InvalidOperationException>(() => sub.StopDunning(Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void StopDunning_CalledTwice_Throws()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.RecordChargeFailure(at, Dunning);
        sub.StopDunning(at);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.StopDunning(at));
        Assert.Equal("platform.subscription.dunning_already_held", ex.Message);
    }

    // The mirror: resuming clears the hold and changes nothing else — same DunningAttempt, no reset.
    [Fact]
    public void RestartDunning_AfterAStop_ClearsTheHold_KeepsDunningAttempt_AndRaisesEvent()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.RecordChargeFailure(at, Dunning); // attempt 1
        sub.StopDunning(at);
        var heldNextCharge = sub.NextChargeAt;

        sub.RestartDunning(at + TimeSpan.FromHours(1));

        Assert.Null(sub.DunningHeldAt);
        Assert.Equal(1, sub.DunningAttempt);            // no reset
        Assert.Equal(heldNextCharge, sub.NextChargeAt);  // the paused schedule, exactly
        var e = Assert.IsType<SubscriptionDunningRestarted>(sub.DomainEvents.Last());
        Assert.Equal(1, e.DunningAttempt);
    }

    [Fact]
    public void RestartDunning_WithoutAPriorStop_Throws()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.RecordChargeFailure(at, Dunning);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RestartDunning(at));
        Assert.Equal("platform.subscription.dunning_not_held", ex.Message);
    }

    // #3180b — the convert-CTA attaches the card-on-file near the end of a no-card trial.
    [Fact]
    public void AttachPaymentMethod_RecordsTheCard_AndRaisesAnEvent()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var methodId = BillingPaymentMethodId.New();

        sub.AttachPaymentMethod(methodId, Now + TimeSpan.FromDays(13));

        Assert.Equal(methodId, sub.PaymentMethodId);
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionPaymentMethodAttached a && a.MethodId == methodId);
    }

    [Fact]
    public void AttachPaymentMethod_OnACancelledSubscription_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Cancel(Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    // --- #3212 — the in-flight-charge mechanism + the two latent-bug fixes ---

    // Latent-bug fix: without this the first renewal after a trial-convert never fires (Active + NextChargeAt null).
    [Fact]
    public void Activate_ArmsNextChargeAt_AtThePaidPeriodEnd()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var periodEnd = Now + TimeSpan.FromDays(30);

        sub.Activate(Now, periodEnd);

        Assert.Equal(periodEnd, sub.NextChargeAt);
    }

    // Latent-bug fix: a Suspended subject must not keep a due NextChargeAt, or the sweep re-charges it.
    [Fact]
    public void Suspend_ClearsNextChargeAt()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.MarkPastDue(Now + TimeSpan.FromDays(30));

        sub.Suspend(Now + TimeSpan.FromDays(37));

        Assert.Null(sub.NextChargeAt);
    }

    [Fact]
    public void RecordChargeFailure_ArmsTheNextRetry_OnTheOwnerRuledSchedule()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);

        sub.RecordChargeFailure(at, Dunning);                       // 1st failure → retry +1d
        Assert.Equal(at + TimeSpan.FromDays(1), sub.NextChargeAt);

        var at2 = at + TimeSpan.FromDays(1);
        sub.RecordChargeFailure(at2, Dunning);                      // 2nd failure → retry +3d
        Assert.Equal(at2 + TimeSpan.FromDays(3), sub.NextChargeAt);
    }

    [Fact]
    public void BeginCharge_ArmsTheInFlightMarker_AndRaisesAnEvent()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);

        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, at);

        Assert.Equal(at, sub.ChargeInitiatedAt);
        Assert.Equal("order-1", sub.PendingChargeOrderId);
        Assert.Contains(sub.DomainEvents,
            e => e is SubscriptionChargeInitiated { OrderId: "order-1", Purpose: BillingChargePurpose.Renewal });
    }

    [Fact]
    public void BeginCharge_WhenAlreadyInFlight_Throws()
    {
        var sub = WithCard();
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.BeginCharge("order-2", BillingChargePurpose.Renewal, Now));
        Assert.Equal("platform.subscription.charge_already_in_flight", ex.Message);
    }

    [Fact]
    public void BeginCharge_WithNoPaymentMethod_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30)); // Active but never attached a card

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.BeginCharge("order-1", BillingChargePurpose.Renewal, Now));
        Assert.Equal("platform.subscription.no_payment_method", ex.Message);
    }

    [Fact]
    public void BeginCharge_OnASuspendedSubscription_Throws()
    {
        var sub = WithCard();
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.MarkPastDue(Now + TimeSpan.FromDays(30));
        sub.Suspend(Now + TimeSpan.FromDays(37));

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.BeginCharge("order-1", BillingChargePurpose.Renewal, Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    // #5192 — the acquirer's own reference is a SECOND write onto the marker BeginCharge already armed,
    // never a BeginCharge parameter: it does not exist until the acquirer answers.
    [Fact]
    public void RecordAcquirerReference_SetsIt_OnAnAlreadyInFlightCharge()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, at);

        sub.RecordAcquirerReference("inv-42");

        Assert.Equal("inv-42", sub.PendingChargeAcquirerReference);
    }

    [Fact]
    public void RecordAcquirerReference_WithNoChargeInFlight_Throws()
    {
        var sub = WithCard();
        sub.Activate(Now, Now + TimeSpan.FromDays(30)); // Active, but no charge armed

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RecordAcquirerReference("inv-42"));
        Assert.Equal("platform.subscription.no_charge_in_flight", ex.Message);
    }

    [Fact]
    public void RecordAcquirerReference_WithNoReference_Throws()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, at);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RecordAcquirerReference("  "));
        Assert.Equal("platform.subscription.charge_acquirer_reference_required", ex.Message);
    }

    [Fact]
    public void Renew_ClearsTheInFlightMarker_SoTheRowIsSweptAgain()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, at);
        sub.RecordAcquirerReference("inv-42");

        sub.Renew(at, at + TimeSpan.FromDays(30), at + TimeSpan.FromDays(30));

        Assert.Null(sub.ChargeInitiatedAt);
        Assert.Null(sub.PendingChargeOrderId);
        Assert.Null(sub.PendingChargeAcquirerReference);
    }

    [Fact]
    public void RecordChargeFailure_ClearsTheInFlightMarker()
    {
        var sub = WithCard();
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, at);

        sub.RecordChargeFailure(at, Dunning);

        Assert.Null(sub.ChargeInitiatedAt);
        Assert.Null(sub.PendingChargeOrderId);
    }

    [Fact]
    public void GrantsAtLeast_StarterSubject_FailsAnAtLeastBusinessCheck()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Starter, BillingPeriod.Month, Now, Trial);

        Assert.False(sub.GrantsAtLeast(SubscriptionPlan.Business, Now));
    }

    [Fact]
    public void GrantsAtLeast_BusinessSubject_PassesAnAtLeastStarterCheck()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Business, BillingPeriod.Month, Now, Trial);

        Assert.True(sub.GrantsAtLeast(SubscriptionPlan.Starter, Now));
    }

    [Fact]
    public void GrantsAtLeast_FollowsStatusJustLikeGrantsPro_NotJustPlanRank()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Business, BillingPeriod.Month, Now, Trial);

        // Elapsed trial: GrantsPro goes false, so GrantsAtLeast must too, even though the plan itself
        // still outranks the requested minimum — the check is BOTH status-live AND tier-ranked.
        Assert.False(sub.GrantsPro(Now + Trial + TimeSpan.FromSeconds(1)));
        Assert.False(sub.GrantsAtLeast(SubscriptionPlan.Starter, Now + Trial + TimeSpan.FromSeconds(1)));
    }

    // --- #4482 — ScheduleCancellation (deferred cancel) ---

    [Fact]
    public void ScheduleCancellation_FromActive_KeepsStatusAndPro_ButStopsFutureCharging()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var periodEnd = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, periodEnd);

        sub.ScheduleCancellation(Now + TimeSpan.FromDays(5));

        Assert.Equal(SubscriptionStatus.Active, sub.Status); // access continues — this is NOT Cancel()
        Assert.True(sub.CancelRequested);
        Assert.Null(sub.NextChargeAt); // no further renewal charge
        Assert.True(sub.GrantsPro(Now + TimeSpan.FromDays(5)));
        var e = Assert.IsType<SubscriptionCancellationScheduled>(sub.DomainEvents.Last());
        Assert.Equal(periodEnd, e.EffectiveAt);
    }

    [Fact]
    public void ScheduleCancellation_FromTrialing_UsesTrialEndsAt_AsEffectiveAt()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        sub.ScheduleCancellation(Now + TimeSpan.FromDays(2));

        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);
        Assert.True(sub.CancelRequested);
        var e = Assert.IsType<SubscriptionCancellationScheduled>(sub.DomainEvents.Last());
        Assert.Equal(Now + Trial, e.EffectiveAt);
    }

    [Fact]
    public void ScheduleCancellation_Twice_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.ScheduleCancellation(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ScheduleCancellation(Now));
        Assert.Equal("platform.subscription.cancellation_already_scheduled", ex.Message);
    }

    [Fact]
    public void ScheduleCancellation_OnPastDue_Throws_NoCleanPeriodEndToHonour()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.MarkPastDue(at);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ScheduleCancellation(at));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void ScheduleCancellation_OnAlreadyCancelled_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Cancel(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ScheduleCancellation(Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void ScheduleCancellation_WhileAChargeIsInFlight_Throws_NeverRacesTheChargeSweep()
    {
        var sub = WithCard();
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.ScheduleCancellation(Now));
        Assert.Equal("platform.subscription.charge_already_in_flight", ex.Message);
    }

    [Fact]
    public void Cancel_AfterAScheduledCancellation_ClearsCancelRequested()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var periodEnd = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, periodEnd);
        sub.ScheduleCancellation(Now);

        sub.Cancel(periodEnd);

        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);
        Assert.False(sub.CancelRequested);
        Assert.False(sub.GrantsPro(periodEnd));
    }

    [Fact]
    public void Activate_OnAFreshResubscribe_ResetsAnyStaleCancelRequested()
    {
        // Defensive: Activate is also the resubscribe path (A_Cancelled_Subject_Can_Resubscribe_By_
        // Activating above) — a fresh activation must never inherit a stale scheduled-cancellation flag.
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.ScheduleCancellation(Now);
        sub.Cancel(Now + TimeSpan.FromDays(30));

        sub.Activate(Now + TimeSpan.FromDays(31), Now + TimeSpan.FromDays(61));

        Assert.False(sub.CancelRequested);
    }

    // --- #4537 — SubscriptionDiscount / comp ---

    [Fact]
    public void GrantDiscount_SetsDiscount_AndRaisesAnEvent()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        sub.GrantDiscount(100, "related party", validForPeriods: null, Now);

        Assert.NotNull(sub.Discount);
        Assert.True(sub.Discount!.Value.IsFullComp);
        Assert.Equal("related party", sub.Discount.Value.Reason);
        Assert.Null(sub.Discount.Value.RemainingPeriods);
        var e = Assert.IsType<SubscriptionDiscountGranted>(sub.DomainEvents.Last());
        Assert.Equal(100, e.PercentOff);
    }

    [Fact]
    public void GrantDiscount_OnACancelledSubscription_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Cancel(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.GrantDiscount(50, "promo", 3, Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void GrantDiscount_WithAnOutOfRangePercent_Throws(int percentOff)
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.GrantDiscount(percentOff, "promo", null, Now));
        Assert.Equal("platform.subscription.discount_percent_invalid", ex.Message);
    }

    [Fact]
    public void GrantDiscount_WithABlankReason_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.GrantDiscount(50, "  ", null, Now));
        Assert.Equal("platform.subscription.discount_reason_required", ex.Message);
    }

    [Fact]
    public void GrantDiscount_WithANonPositivePeriodCount_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.GrantDiscount(50, "promo", 0, Now));
        Assert.Equal("platform.subscription.discount_periods_invalid", ex.Message);
    }

    [Fact]
    public void RemoveDiscount_WithNoDiscount_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RemoveDiscount(Now));
        Assert.Equal("platform.subscription.no_discount_to_remove", ex.Message);
    }

    [Fact]
    public void RemoveDiscount_ClearsIt_AndRaisesAnEvent()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.GrantDiscount(50, "promo", null, Now);

        sub.RemoveDiscount(Now + TimeSpan.FromDays(1));

        Assert.Null(sub.Discount);
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionDiscountRemoved);
    }

    [Fact]
    public void APeriodLimitedDiscount_CountsDownOnEveryRenewal_AndExpiresAtZero()
    {
        var sub = Subscription.StartTrial(APractitioner(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var periodEnd = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, periodEnd); // 1st period consumes one of the 2 remaining
        sub.GrantDiscount(50, "promo", validForPeriods: 2, Now);

        Assert.Equal(2, sub.Discount!.Value.RemainingPeriods);

        sub.Renew(periodEnd, periodEnd + TimeSpan.FromDays(30), periodEnd + TimeSpan.FromDays(30));
        Assert.Equal(1, sub.Discount!.Value.RemainingPeriods);

        var secondRenewAt = periodEnd + TimeSpan.FromDays(30);
        sub.Renew(secondRenewAt, secondRenewAt + TimeSpan.FromDays(30), secondRenewAt + TimeSpan.FromDays(30));
        Assert.Null(sub.Discount);
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionDiscountExpired);
    }

    [Fact]
    public void AnIndefiniteDiscount_NeverCountsDown()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var periodEnd = Now + TimeSpan.FromDays(30);
        sub.GrantDiscount(100, "related party", validForPeriods: null, Now);

        sub.Activate(Now, periodEnd);
        sub.RecordCompedRenewal(periodEnd, periodEnd + TimeSpan.FromDays(30));

        Assert.NotNull(sub.Discount);
        Assert.True(sub.Discount!.Value.IsFullComp);
    }

    [Fact]
    public void RecordCompedRenewal_AdvancesThePeriod_ResetsDunning_AndRecordsAZeroSettlementWithReason()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var periodEnd = Now + TimeSpan.FromDays(30);
        sub.GrantDiscount(100, "related party", null, Now);
        sub.Activate(Now, periodEnd);

        var nextPeriodEnd = periodEnd + TimeSpan.FromDays(30);
        sub.RecordCompedRenewal(periodEnd, nextPeriodEnd);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(nextPeriodEnd, sub.CurrentPeriodEndsAt);
        Assert.Equal(0, sub.DunningAttempt);
        // Never armed a charge — a comped subject must never reach the acquirer.
        Assert.Null(sub.ChargeInitiatedAt);
        Assert.Null(sub.PendingChargeOrderId);
        var e = Assert.IsType<SubscriptionRenewedWithoutCharge>(sub.DomainEvents.Last());
        Assert.Equal(0, e.Amount.Kopecks);
        Assert.Equal("related party", e.Reason);
    }

    [Fact]
    public void RecordCompedRenewal_WithoutAFullDiscount_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var periodEnd = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, periodEnd);
        sub.GrantDiscount(50, "promo", null, Now); // partial, not a comp

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.RecordCompedRenewal(periodEnd, periodEnd + TimeSpan.FromDays(30)));
        Assert.Equal("platform.subscription.comp_requires_full_discount", ex.Message);
    }

    [Fact]
    public void BeginCharge_OnAFullyCompedSubscription_Throws_ItMustNeverReachTheAcquirer()
    {
        var sub = WithCard();
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.GrantDiscount(100, "related party", null, Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.BeginCharge("order-1", BillingChargePurpose.Renewal, Now));
        Assert.Equal("platform.subscription.comped_subscription_no_charge", ex.Message);
    }

    [Fact]
    public void Renew_OnAFullyCompedSubscription_Throws_UseRecordCompedRenewalInstead()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var periodEnd = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, periodEnd);
        sub.GrantDiscount(100, "related party", null, Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.Renew(periodEnd, periodEnd + TimeSpan.FromDays(30), periodEnd + TimeSpan.FromDays(30)));
        Assert.Equal("platform.subscription.comped_subscription_no_charge", ex.Message);
    }

    [Fact]
    public void RecordChargeFailure_OnAFullyCompedSubscription_Throws_ItCanNeverFailAChargeItWasNeverSent()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var at = Now + TimeSpan.FromDays(30);
        sub.Activate(Now, at);
        sub.GrantDiscount(100, "related party", null, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.RecordChargeFailure(at, Dunning));
        Assert.Equal("platform.subscription.comped_subscription_no_charge", ex.Message);
    }

    [Fact]
    public void SubscriptionDiscount_Apply_ReducesTheListPriceByThePercentage()
    {
        var discount = SubscriptionDiscount.Create(25, "partner rate", 6);

        var discounted = discount.Apply(FlowOS.BuildingBlocks.Domain.Monetary.Money.FromUah(500));

        Assert.Equal(375m, discounted.Uah);
    }

    [Fact]
    public void SubscriptionDiscount_FullComp_ReducesTheListPriceToZero()
    {
        var discount = SubscriptionDiscount.Create(100, "related party", null);

        var discounted = discount.Apply(FlowOS.BuildingBlocks.Domain.Monetary.Money.FromUah(1500));

        Assert.Equal(0m, discounted.Uah);
    }

    // --- #6036 — SigningIdentity ---

    [Fact]
    public void SetSignerIdentity_SetsIt_AndRaisesAnEvent()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        var identity = new SigningIdentity("Наталя Коваль", SignerRole.AuthorizedRepresentative, "1234567890");

        sub.SetSignerIdentity(identity, Now);

        Assert.Equal(identity, sub.SignerIdentity);
        var e = Assert.IsType<SubscriptionSignerIdentitySet>(sub.DomainEvents.Last());
        Assert.Equal("Наталя Коваль", e.FullName);
        Assert.Equal(SignerRole.AuthorizedRepresentative, e.Role);
    }

    [Fact]
    public void SetSignerIdentity_CalledAgain_Replaces_TheIdentity()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.SetSignerIdentity(new SigningIdentity("First Signer", SignerRole.AccountHolder, null), Now);

        var replacement = new SigningIdentity("Second Signer", SignerRole.AuthorizedRepresentative, "0987654321");
        sub.SetSignerIdentity(replacement, Now);

        Assert.Equal(replacement, sub.SignerIdentity);
    }

    [Fact]
    public void SetSignerIdentity_OnACancelledSubscription_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);
        sub.Cancel(Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.SetSignerIdentity(new SigningIdentity("Name", SignerRole.AccountHolder, null), Now));
        Assert.Equal("platform.subscription.invalid_transition", ex.Message);
    }

    [Fact]
    public void SetSignerIdentity_WithABlankName_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.SetSignerIdentity(new SigningIdentity("   ", SignerRole.AccountHolder, null), Now));
        Assert.Equal("platform.subscription.signer_name_required", ex.Message);
    }

    [Fact]
    public void SetSignerIdentity_WithAnUndefinedRole_Throws()
    {
        var sub = Subscription.StartTrial(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, Trial);

        var ex = Assert.Throws<InvalidOperationException>(
            () => sub.SetSignerIdentity(new SigningIdentity("Name", (SignerRole)999, null), Now));
        Assert.Equal("platform.subscription.signer_role_required", ex.Message);
    }

    // DEC-415 (#10646) — the operator grant: Active, comped, renewed without a charge; refused only when already Active AND comped.
    [Fact]
    public void StartGranted_IsActiveAndComped_WithAPeriodEnd_AndNoChargeArmedBeforeIt()
    {
        var sub = Subscription.StartGranted(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, "Partner studio, agreed", null);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.True(sub.Discount is { IsFullComp: true });
        Assert.Equal(Now.AddMonths(1), sub.CurrentPeriodEndsAt);
        Assert.Equal(sub.CurrentPeriodEndsAt, sub.NextChargeAt);
        Assert.True(sub.GrantsPro(Now));
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionActivated);
    }

    [Fact]
    public void GrantByOperator_OnACancelledRow_ReactivatesIt()
    {
        var sub = WithCard();
        sub.Activate(Now, Now.AddMonths(1));
        sub.Cancel(Now.AddDays(5));
        Assert.False(sub.GrantsPro(Now.AddDays(6)));

        sub.GrantByOperator(Now.AddDays(6), "Support: wrongly cancelled", 2);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.CancelledAt);
        Assert.Equal(2, sub.Discount!.Value.RemainingPeriods);
        Assert.True(sub.GrantsPro(Now.AddDays(6)));
    }

    [Fact]
    public void GrantByOperator_OnAnActiveCompedRow_IsRefused()
    {
        var sub = Subscription.StartGranted(AStudio(), SubscriptionPlan.Pro, BillingPeriod.Month, Now, "Partner studio, agreed", null);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.GrantByOperator(Now, "Again, by mistake", null));

        Assert.Equal("platform.subscription.already_granted", ex.Message);
    }

    [Fact]
    public void GrantByOperator_OnAnActivePayingRow_AddsTheComp_AndKeepsThePaidPeriod()
    {
        var sub = WithCard();
        sub.Activate(Now, Now.AddMonths(1));
        var periodEnd = sub.CurrentPeriodEndsAt;

        sub.GrantByOperator(Now, "Partner from now on", null);

        Assert.True(sub.Discount is { IsFullComp: true });
        Assert.Equal(periodEnd, sub.CurrentPeriodEndsAt);
        Assert.Single(sub.DomainEvents, e => e is SubscriptionActivated);
    }

    [Fact]
    public void GrantByOperator_WhileAChargeIsInFlight_IsRefused_AndTheCallbackStillRenews()
    {
        var sub = WithCard();
        sub.Activate(Now, Now.AddMonths(1));
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.GrantByOperator(Now, "Partner from now on", null));

        Assert.Equal("platform.subscription.charge_already_in_flight", ex.Message);
        Assert.Null(sub.Discount);
        Assert.Equal("order-1", sub.PendingChargeOrderId);
        sub.Renew(Now, Now.AddMonths(2), Now.AddMonths(2));
        Assert.Null(sub.ChargeInitiatedAt);
    }

    [Fact]
    public void GrantDiscount_OfAFullComp_WhileAChargeIsInFlight_IsRefused_AndTheFailureCanStillBeRecorded()
    {
        var sub = WithCard();
        sub.Activate(Now, Now.AddMonths(1));
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.GrantDiscount(100, "related party", null, Now));

        Assert.Equal("platform.subscription.charge_already_in_flight", ex.Message);
        Assert.Null(sub.Discount);
        sub.RecordChargeFailure(Now, Dunning);
        Assert.Null(sub.ChargeInitiatedAt);
    }

    [Fact]
    public void GrantDiscount_OfAPartialDiscount_WhileAChargeIsInFlight_IsAllowed()
    {
        var sub = WithCard();
        sub.Activate(Now, Now.AddMonths(1));
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, Now);

        sub.GrantDiscount(50, "promo", null, Now);

        Assert.Equal(50, sub.Discount!.Value.PercentOff);
        sub.Renew(Now, Now.AddMonths(2), Now.AddMonths(2));
    }

    [Fact]
    public void GrantByOperator_WithoutAReason_IsRefused_BeforeAnythingMoves()
    {
        var sub = WithCard();
        sub.ExpireTrial(Now.AddDays(20));

        Assert.Throws<InvalidOperationException>(() => sub.GrantByOperator(Now.AddDays(21), " ", null));

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
    }

    [Fact]
    public void SuspendByOperator_FromTrialing_Suspends_AndRefusesASuspendedRow()
    {
        var sub = WithCard();

        sub.SuspendByOperator(Now);

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.Null(sub.NextChargeAt);
        Assert.Throws<InvalidOperationException>(() => sub.SuspendByOperator(Now));
    }

    [Fact]
    public void LiftOperatorSuspension_WithPaidTimeAhead_ReturnsToActive_ReArmsTheCharge_AndCreatesNoDiscount()
    {
        var sub = WithCard();
        sub.Activate(Now, Now.AddDays(20));
        sub.SuspendByOperator(Now.AddDays(1));

        sub.LiftOperatorSuspension(Now.AddDays(2));

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.False(sub.SuspendedByOperator);
        Assert.Equal(Now.AddDays(20), sub.NextChargeAt);
        Assert.Null(sub.Discount);
        Assert.True(sub.GrantsPro(Now.AddDays(2)));
        Assert.Equal(SubscriptionStatus.Active, Assert.IsType<SubscriptionSuspensionLifted>(sub.DomainEvents.Last()).ReturnedTo);
    }

    [Fact]
    public void LiftOperatorSuspension_OfATrialStillRunning_ReturnsToTrialing()
    {
        var sub = WithCard();
        sub.SuspendByOperator(Now);

        sub.LiftOperatorSuspension(Now.AddDays(1));

        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);
        Assert.True(sub.GrantsPro(Now.AddDays(1)));
    }

    [Fact]
    public void LiftOperatorSuspension_WithNothingPaidAndNoTrial_ReturnsToSuspended_GrantsNoPro_AndLetsAPaymentThrough()
    {
        var sub = WithCard();
        sub.Activate(Now, Now.AddDays(5));
        sub.SuspendByOperator(Now.AddDays(1));
        var later = Now.AddDays(30);

        sub.LiftOperatorSuspension(later);

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.False(sub.SuspendedByOperator);
        Assert.False(sub.GrantsPro(later));
        Assert.Null(sub.Discount);
        sub.Activate(later, later.AddDays(30));
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
    }

    [Fact]
    public void LiftOperatorSuspension_IsRefusedUnlessAnOperatorSuspendedTheRow()
    {
        var active = WithCard();
        active.Activate(Now, Now.AddDays(20));
        var dunned = WithCard();
        dunned.Activate(Now, Now.AddDays(20));
        dunned.Suspend(Now);

        Assert.Equal("platform.subscription.not_suspended_by_operator", Assert.Throws<InvalidOperationException>(() => active.LiftOperatorSuspension(Now)).Message);
        Assert.Equal("platform.subscription.not_suspended_by_operator", Assert.Throws<InvalidOperationException>(() => dunned.LiftOperatorSuspension(Now)).Message);
    }

    [Fact]
    public void SuspendByOperator_WhileAChargeIsInFlight_IsRefused_AndTheCallbackStillRenews()
    {
        var sub = WithCard();
        sub.Activate(Now, Now.AddMonths(1));
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sub.SuspendByOperator(Now));

        Assert.Equal("platform.subscription.charge_already_in_flight", ex.Message);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.False(sub.SuspendedByOperator);
        Assert.Equal("order-1", sub.PendingChargeOrderId);
        sub.Renew(Now, Now.AddMonths(2), Now.AddMonths(2));
        Assert.Null(sub.ChargeInitiatedAt);
        sub.SuspendByOperator(Now);
        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
    }

    [Fact]
    public void SuspendByOperator_AfterAFailedChargeResolved_Suspends()
    {
        var sub = WithCard();
        sub.Activate(Now, Now.AddMonths(1));
        sub.BeginCharge("order-1", BillingChargePurpose.Renewal, Now);
        sub.RecordChargeFailure(Now, Dunning);

        sub.SuspendByOperator(Now);

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.True(sub.SuspendedByOperator);
    }
}
