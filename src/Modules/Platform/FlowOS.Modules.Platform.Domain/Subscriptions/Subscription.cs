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
        _domainEvents.Add(new SubscriptionCancelled(Id, Subject, now));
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
