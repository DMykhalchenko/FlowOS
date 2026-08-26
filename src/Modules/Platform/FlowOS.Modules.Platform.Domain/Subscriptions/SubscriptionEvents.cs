// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// Raised on the Subscription aggregate as it moves through its lifecycle (#3178). The domain-event outbox
// (#2544) is shipped and its interceptor is UNIVERSAL — registered open-generic on every DbContext, it
// reads IHasDomainEvents off the ChangeTracker at save time, so these events drain to the outbox
// ATOMICALLY with the save with no per-context wiring (the standard Ignore(x => x.DomainEvents) EF mapping
// is required hygiene, not an opt-out). They sit in the outbox handled-without-consumer until an
// IOutboxEventHandler subscribes — none is needed for #3178, because the synchronous Pro-gate (#3179)
// reads GrantsPro directly. A consumer is added later only for asynchronous reaction (receipt, revenue
// metrics #347).

public sealed record SubscriptionTrialStarted(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, SubscriptionPlan Plan,
    DateTimeOffset StartedAt, DateTimeOffset TrialEndsAt);

public sealed record SubscriptionActivated(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, SubscriptionPlan Plan, DateTimeOffset ActivatedAt);

public sealed record SubscriptionMarkedPastDue(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At);

public sealed record SubscriptionSuspended(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At);

public sealed record SubscriptionCancelled(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At);

// The subject requested cancellation (#4482) — access continues until EffectiveAt (the current paid
// period's/trial's end), then SubscriptionBillingScheduler's finalize sweep calls Cancel(). Distinct from
// SubscriptionCancelled: nothing has lapsed yet, this only stops the next renewal.
public sealed record SubscriptionCancellationScheduled(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At, DateTimeOffset EffectiveAt);

// The 14-day trial ended with no confirmed payment method → the subject lapsed to Suspended (#3180,
// owner ruling 2026-07-21). Distinct from SubscriptionCancelled: nobody chose to leave, the trial simply
// ran out unpaid.
public sealed record SubscriptionTrialExpired(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At);

// A recurring charge succeeded and the paid period advanced (#3180). CurrentPeriodEndsAt is the new
// period end; a receipt consumer (#334) and revenue metrics (#347) subscribe to this later.
public sealed record SubscriptionRenewed(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At, DateTimeOffset CurrentPeriodEndsAt);

// A recurring charge failed (#3180). DunningAttempt is the running failure count; the dunning worker
// reacts to schedule the next retry or, once the limit is reached, the subject is already Suspended.
public sealed record SubscriptionChargeFailed(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At, int DunningAttempt);

// A card-on-file was attached to the subscription (#3180b) — the convert-CTA collected it near trial end,
// or the subject replaced it. The convert-charge scheduler (#3180d) reacts to a trial that now has one.
public sealed record SubscriptionPaymentMethodAttached(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, BillingPaymentMethodId MethodId, DateTimeOffset At);

// A recurring charge was ISSUED to the provider for this subject (#3212) — the in-flight marker was armed
// with OrderId. Audit trail for the async money path; a future stuck-charge alert consumer subscribes here.
// Not the RESULT (that is SubscriptionRenewed/Activated/ChargeFailed via the webhook) — only that a charge
// was started.
public sealed record SubscriptionChargeInitiated(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, string OrderId, BillingChargePurpose Purpose, DateTimeOffset At);
