// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// A Pro subscription for ONE subject — a studio (TenantId) or a solo practitioner (PlatformActorId),
// discriminated by SubscriptionSubject (#3175/#3178). Platform-scoped and marker-less (neither
// ITenantOwned nor IPlatformOwned) — the same shape as Tenant/ConversionLead in this module, because it
// owns EITHER identity and must not carry a tenant FK (anti-capture; PlatformDbContext is never joined to
// a TenantDbContext).
//
// The FREE/core product is the ABSENCE of a subscription, not a state here — a subject with no row simply
// is not Pro, which the entitlement gate (#3179) treats as the whole free product, never an error.
//
// This aggregate models the subscription STATE + the Pro entitlement it grants. It does NOT touch a
// payment provider — charging, trials-as-money, dunning timers and webhook reconciliation are #3180; this
// is the state those drive.
public sealed class Subscription : IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public SubscriptionId Id { get; private set; }
    public SubscriptionSubject Subject { get; private set; }
    public SubscriptionPlan Plan { get; private set; }
    public SubscriptionStatus Status { get; private set; }

    // The billing cadence this subject bought (DEC-093, #4531) — set once at StartTrial and read by every
    // renewal (InitiateSubscriptionChargeHandler's amount, ReconcileBillingWebhookHandler's period-end),
    // so a six-month purchase keeps renewing six-monthly rather than drifting to a flat monthly charge.
    public BillingPeriod Period { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }

    // Set while Trialing — the instant the trial stops granting Pro unless a payment has moved it to Active.
    public DateTimeOffset? TrialEndsAt { get; private set; }

    // The paid period's end, set on Activate (advanced by #3180's renewals). Null until first activation.
    public DateTimeOffset? CurrentPeriodEndsAt { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    // Set by ScheduleCancellation (#4482) — the subject asked to leave but the current paid period/trial
    // isn't over yet. Access continues (Status is untouched) until SubscriptionBillingScheduler's finalize
    // sweep sees the period end has passed and calls Cancel(). Cleared once that happens (Cancel resets it
    // implicitly by moving to the terminal Cancelled status, which ScheduleCancellation itself refuses).
    public bool CancelRequested { get; private set; }

    // The running count of consecutive failed renewal charges (#3180). Reset to 0 on a successful Renew;
    // when it reaches the caller's dunning limit the subject is Suspended.
    public int DunningAttempt { get; private set; }

    // When the renewal scheduler (#3180d) should next attempt a charge. Set on Renew; null while Trialing
    // or before the first renewal, and after Cancel/Suspend (nothing left to charge).
    public DateTimeOffset? NextChargeAt { get; private set; }

    // The card-on-file to charge (#3180b). Null during the no-card trial (owner ruling: a trial starts
    // with no card, the convert-CTA collects it); a confirmed method is the precondition for auto-renewal.
    public BillingPaymentMethodId? PaymentMethodId { get; private set; }

    // The in-flight-charge marker (#3212). A recurring charge is ISSUED by the scheduler but its
    // authoritative result arrives LATER on the webhook — between the two a crash, a re-sweep, or a lost
    // callback is possible. ChargeInitiatedAt is the watermark: non-null ⇒ a charge is in flight, and the
    // due-for-charge query excludes such a row so a re-sweep cannot fire a SECOND charge. PendingChargeOrderId
    // is the STABLE provider order_id minted once and persisted BEFORE the POST, so a crash-retry reuses it
    // (same order_id ⇒ the provider's own idempotency + our (order_id,status) dedup collapse a redelivery)
    // and a lost callback is resolved by a status re-query on it — never a re-charge. Cleared only when a
    // terminal reconcile (Renew/Activate/RecordChargeFailure/ExpireTrial) resolves the attempt.
    public DateTimeOffset? ChargeInitiatedAt { get; private set; }
    public string? PendingChargeOrderId { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private Subscription() { }

    private Subscription(SubscriptionId id, SubscriptionSubject subject, SubscriptionPlan plan, DateTimeOffset now)
    {
        Id = id;
        Subject = subject;
        Plan = plan;
        StartedAt = now;
    }

    // The way in: a subject starts a Pro trial. Trial length is passed by the caller (the 14-day default
    // is a composition decision, #3180 — the aggregate only needs it to be positive). One subscription per
    // subject is a cross-row rule the aggregate cannot see — the application checks the repository first
    // and a DB unique index on (subject_kind, subject_id) is the hard backstop.
    public static Subscription StartTrial(
        SubscriptionSubject subject, SubscriptionPlan plan, BillingPeriod period, DateTimeOffset now, TimeSpan trialLength)
    {
        if (trialLength <= TimeSpan.Zero)
            throw new InvalidOperationException("platform.subscription.trial_length_invalid");

        var subscription = new Subscription(SubscriptionId.New(), subject, plan, now)
        {
            Status = SubscriptionStatus.Trialing,
            Period = period,
            TrialEndsAt = now + trialLength,
        };
        subscription._domainEvents.Add(new SubscriptionTrialStarted(subscription.Id, subject, plan, now, subscription.TrialEndsAt!.Value));
        return subscription;
    }

    // Payment succeeded (trial converted, past-due recovered, or a lapsed subject resubscribed). Sets the
    // paid period end. Refuses only an already-Active subscription — activating what is active is a caller
    // bug, not an idempotent no-op.
    public void Activate(DateTimeOffset now, DateTimeOffset currentPeriodEndsAt)
    {
        if (Status == SubscriptionStatus.Active)
            throw new InvalidOperationException("platform.subscription.invalid_transition");

        Status = SubscriptionStatus.Active;
        TrialEndsAt = null;
        CurrentPeriodEndsAt = currentPeriodEndsAt;
        // Arm the first renewal at the paid-period end. Without this an activated subject sits Active with
        // NextChargeAt null, so the renewal sweep (Active + NextChargeAt<=now) never fires and the FIRST
        // renewal after a trial-convert silently never happens (#3212 — a latent hole in shipped 3180a/b).
        NextChargeAt = currentPeriodEndsAt;
        CancelledAt = null;
        CancelRequested = false;
        ClearInFlightCharge();
        _domainEvents.Add(new SubscriptionActivated(Id, Subject, Plan, now));
    }

    // A renewal charge failed — enter the dunning grace (billing-ux). Only an Active subscription can go
    // past-due; a trial that is not paid simply lapses, it does not become PastDue.
    public void MarkPastDue(DateTimeOffset now)
    {
        if (Status != SubscriptionStatus.Active)
            throw new InvalidOperationException("platform.subscription.invalid_transition");

        Status = SubscriptionStatus.PastDue;
        _domainEvents.Add(new SubscriptionMarkedPastDue(Id, Subject, now));
    }

    // Dunning exhausted (or a billing suspension) — the subject lapses to core-only, data preserved.
    public void Suspend(DateTimeOffset now)
    {
        if (Status is not (SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            throw new InvalidOperationException("platform.subscription.invalid_transition");

        Status = SubscriptionStatus.Suspended;
        // Nothing left to charge — disarm the clock and any in-flight attempt, else a Suspended subject is
        // still swept and charged (#3212; the field contract already promised this but only Cancel honoured it).
        NextChargeAt = null;
        ClearInFlightCharge();
        _domainEvents.Add(new SubscriptionSuspended(Id, Subject, now));
    }

    // The subject cancels, right now. Terminal for this row until they resubscribe (Activate). Cancelling
    // an already cancelled subscription is refused. Called directly for an immediate cancel (PastDue has no
    // clean period-end left to honour — see ScheduleCancellation) and by the finalize sweep once a
    // ScheduleCancellation's EffectiveAt has passed.
    public void Cancel(DateTimeOffset now)
    {
        if (Status == SubscriptionStatus.Cancelled)
            throw new InvalidOperationException("platform.subscription.invalid_transition");

        Status = SubscriptionStatus.Cancelled;
        CancelledAt = now;
        CancelRequested = false;
        NextChargeAt = null;
        ClearInFlightCharge();
        _domainEvents.Add(new SubscriptionCancelled(Id, Subject, now));
    }

    // The subject asks to leave (#4482) but keeps full access — Status is untouched, matching the
    // blueprint's "active until <date>" contract — until SubscriptionBillingScheduler's finalize sweep sees
    // EffectiveAt has passed and calls Cancel(). Only Active/Trialing are eligible: a PastDue subscription's
    // last successful period already lapsed (that is why it is dunning), so there is no clean period-end
    // left to honour — Cancel() directly is the right call there. Refused while a charge is in flight so
    // this can never race the charge sweep's own reconcile.
    public void ScheduleCancellation(DateTimeOffset now)
    {
        if (Status is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing))
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (CancelRequested)
            throw new InvalidOperationException("platform.subscription.cancellation_already_scheduled");
        if (ChargeInitiatedAt is not null)
            throw new InvalidOperationException("platform.subscription.charge_already_in_flight");

        var effectiveAt = Status == SubscriptionStatus.Trialing ? TrialEndsAt!.Value : CurrentPeriodEndsAt!.Value;
        CancelRequested = true;
        // No further renewal charge — the finalize sweep, not the charge sweep, is what ends this row now.
        NextChargeAt = null;
        _domainEvents.Add(new SubscriptionCancellationScheduled(Id, Subject, now, effectiveAt));
    }

    // The 14-day trial ended with no confirmed payment method → lapse to Suspended (data preserved,
    // reactivatable), NOT Cancelled — nobody chose to leave (#3180, owner ruling 2026-07-21). #3178 left
    // this as "a trial simply lapses" with no transition; this is that transition. The timing is the
    // scheduler's to decide, but the aggregate refuses to expire a trial that is not actually over, so a
    // mis-scheduled call cannot suspend a still-valid trial.
    public void ExpireTrial(DateTimeOffset now)
    {
        if (Status != SubscriptionStatus.Trialing)
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (TrialEndsAt is { } ends && now < ends)
            throw new InvalidOperationException("platform.subscription.trial_not_ended");

        Status = SubscriptionStatus.Suspended;
        TrialEndsAt = null;
        NextChargeAt = null;
        // A failed trial-conversion charge (Smith ruling A: no paid grace for a never-paid card) lands here
        // too, so resolve its in-flight marker (#3212).
        ClearInFlightCharge();
        _domainEvents.Add(new SubscriptionTrialExpired(Id, Subject, now));
    }

    // A recurring charge succeeded — advance the paid period, arm the next charge, and clear dunning.
    // Distinct from Activate (first activation / trial-convert / resubscribe): Renew is the ongoing
    // success path on a subscription that is already Active or recovering from PastDue.
    public void Renew(DateTimeOffset now, DateTimeOffset currentPeriodEndsAt, DateTimeOffset nextChargeAt)
    {
        if (Status is not (SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            throw new InvalidOperationException("platform.subscription.invalid_transition");

        Status = SubscriptionStatus.Active;
        CurrentPeriodEndsAt = currentPeriodEndsAt;
        NextChargeAt = nextChargeAt;
        DunningAttempt = 0;
        ClearInFlightCharge();
        _domainEvents.Add(new SubscriptionRenewed(Id, Subject, now, currentPeriodEndsAt));
    }

    // A recurring charge failed. The first failure moves an Active subscription into the PastDue dunning
    // grace (Pro access preserved) and arms the next retry; each subsequent failure increments the counter
    // and re-arms. When the attempts reach the policy limit the subject is Suspended (access off, data
    // preserved). The retry schedule and the limit are billing POLICY the caller owns (owner ruling 2026-07-22:
    // retry +1d then +3d, suspend after the 3rd failure) — the aggregate only counts, arms and transitions.
    // Arming NextChargeAt here (rather than in a separate consumer) keeps "record the failure" and "when to
    // retry" one atomic decision on the same increment.
    public void RecordChargeFailure(DateTimeOffset now, DunningPolicy policy)
    {
        if (Status is not (SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (policy.MaxAttempts <= 0 || policy.RetryDelays.Count < policy.MaxAttempts - 1)
            throw new InvalidOperationException("platform.subscription.dunning_schedule_invalid");

        DunningAttempt++;
        _domainEvents.Add(new SubscriptionChargeFailed(Id, Subject, now, DunningAttempt));
        ClearInFlightCharge();

        if (DunningAttempt >= policy.MaxAttempts)
        {
            Suspend(now); // also clears NextChargeAt — nothing left to charge
        }
        else
        {
            if (Status == SubscriptionStatus.Active)
                MarkPastDue(now);
            NextChargeAt = now + policy.RetryDelays[DunningAttempt - 1];
        }
    }

    // Records the card-on-file the renewal will charge (#3180b) — the convert-CTA supplies it near the end
    // of a no-card trial, and it can be replaced later. A link, not a lifecycle transition: it does not by
    // itself move the subscription to Active (that is Activate, once the first charge succeeds). Refused on
    // a Cancelled subscription — a subject who has left resubscribes before attaching a card.
    public void AttachPaymentMethod(BillingPaymentMethodId methodId, DateTimeOffset now)
    {
        if (Status == SubscriptionStatus.Cancelled)
            throw new InvalidOperationException("platform.subscription.invalid_transition");

        PaymentMethodId = methodId;
        _domainEvents.Add(new SubscriptionPaymentMethodAttached(Id, Subject, methodId, now));
    }

    // Arms an in-flight recurring charge (#3212): the scheduler mints one order_id, persists it here BEFORE
    // posting to the provider, and commits. From this point the due-for-charge query excludes the row (its
    // ChargeInitiatedAt is non-null), so a re-sweep before the async result lands cannot issue a SECOND
    // charge, and a crash-retry reloads PendingChargeOrderId and reuses the SAME order_id instead of minting
    // a fresh one. The result is applied later by the webhook via Renew / Activate / RecordChargeFailure,
    // each of which clears this marker. A subject with no card, in a non-chargeable state, or already
    // mid-charge is refused — the aggregate backstop to the sweep query's own guards.
    public void BeginCharge(string orderId, BillingChargePurpose purpose, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(orderId))
            throw new InvalidOperationException("platform.subscription.charge_order_required");
        if (PaymentMethodId is null)
            throw new InvalidOperationException("platform.subscription.no_payment_method");
        if (Status is not (SubscriptionStatus.Trialing or SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (ChargeInitiatedAt is not null)
            throw new InvalidOperationException("platform.subscription.charge_already_in_flight");

        ChargeInitiatedAt = now;
        PendingChargeOrderId = orderId;
        _domainEvents.Add(new SubscriptionChargeInitiated(Id, Subject, orderId, purpose, now));
    }

    // The single source of truth the entitlement gate (#3179) reads: does this subscription grant Pro
    // RIGHT NOW? Active and PastDue (dunning grace keeps access, billing-ux) grant it; Trialing grants it
    // only until the trial ends; Suspended/Cancelled do not. A subject with no Subscription at all is not
    // Pro — that is the free product, decided by the absence of a row, not here.
    public bool GrantsPro(DateTimeOffset now) => Status switch
    {
        SubscriptionStatus.Active => true,
        SubscriptionStatus.PastDue => true,
        SubscriptionStatus.Trialing => TrialEndsAt is { } ends && now <= ends,
        _ => false,
    };

    // The tier-rank sibling of GrantsPro (#4476) — same status logic (a subscription must currently be
    // granting access at all), plus a price-rank check on Plan via SubscriptionTierRank rather than the
    // enum's own ordinal. GrantsPro's callers are untouched: this is a new capability, not a replacement.
    public bool GrantsAtLeast(SubscriptionPlan minimumTier, DateTimeOffset now)
        => GrantsPro(now) && SubscriptionTierRank.IsAtLeast(Plan, minimumTier);

    // Resolves the in-flight-charge marker. Called by every terminal transition (Renew/Activate/
    // RecordChargeFailure/ExpireTrial, and Cancel/Suspend) so the row becomes sweep-eligible again once its
    // charge is done. Exactly-once application is guaranteed by the (order_id,status) dedup log, NOT by this
    // flag, so clearing is unconditional — the marker only governs sweep-eligibility.
    private void ClearInFlightCharge()
    {
        ChargeInitiatedAt = null;
        PendingChargeOrderId = null;
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
