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
    public DateTimeOffset StartedAt { get; private set; }

    // Set while Trialing — the instant the trial stops granting Pro unless a payment has moved it to Active.
    public DateTimeOffset? TrialEndsAt { get; private set; }

    // The paid period's end, set on Activate (advanced by #3180's renewals). Null until first activation.
    public DateTimeOffset? CurrentPeriodEndsAt { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    // The running count of consecutive failed renewal charges (#3180). Reset to 0 on a successful Renew;
    // when it reaches the caller's dunning limit the subject is Suspended.
    public int DunningAttempt { get; private set; }

    // When the renewal scheduler (#3180d) should next attempt a charge. Set on Renew; null while Trialing
    // or before the first renewal, and after Cancel/Suspend (nothing left to charge).
    public DateTimeOffset? NextChargeAt { get; private set; }

    // The card-on-file to charge (#3180b). Null during the no-card trial (owner ruling: a trial starts
    // with no card, the convert-CTA collects it); a confirmed method is the precondition for auto-renewal.
    public BillingPaymentMethodId? PaymentMethodId { get; private set; }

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
    public static Subscription StartTrial(SubscriptionSubject subject, SubscriptionPlan plan, DateTimeOffset now, TimeSpan trialLength)
    {
        if (trialLength <= TimeSpan.Zero)
            throw new InvalidOperationException("platform.subscription.trial_length_invalid");

        var subscription = new Subscription(SubscriptionId.New(), subject, plan, now)
        {
            Status = SubscriptionStatus.Trialing,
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
        CancelledAt = null;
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
        _domainEvents.Add(new SubscriptionSuspended(Id, Subject, now));
    }

    // The subject cancels. Terminal for this row until they resubscribe (Activate). Cancelling an already
    // cancelled subscription is refused.
    public void Cancel(DateTimeOffset now)
    {
        if (Status == SubscriptionStatus.Cancelled)
            throw new InvalidOperationException("platform.subscription.invalid_transition");

        Status = SubscriptionStatus.Cancelled;
        CancelledAt = now;
        NextChargeAt = null;
        _domainEvents.Add(new SubscriptionCancelled(Id, Subject, now));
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
        _domainEvents.Add(new SubscriptionRenewed(Id, Subject, now, currentPeriodEndsAt));
    }

    // A recurring charge failed. The first failure moves an Active subscription into the PastDue dunning
    // grace (Pro access preserved); each subsequent failure increments the counter. When the attempts
    // reach the caller's dunning limit the subject is Suspended (access off, data preserved). The retry
    // schedule and the limit are billing POLICY the caller owns (owner ruling: retry +1d/+3d/+7d, suspend
    // after the 3rd) — the aggregate only counts and transitions.
    public void RecordChargeFailure(DateTimeOffset now, int maxAttempts)
    {
        if (Status is not (SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (maxAttempts <= 0)
            throw new InvalidOperationException("platform.subscription.dunning_limit_invalid");

        DunningAttempt++;
        _domainEvents.Add(new SubscriptionChargeFailed(Id, Subject, now, DunningAttempt));

        if (DunningAttempt >= maxAttempts)
            Suspend(now);
        else if (Status == SubscriptionStatus.Active)
            MarkPastDue(now);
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

    public void ClearDomainEvents() => _domainEvents.Clear();
}
