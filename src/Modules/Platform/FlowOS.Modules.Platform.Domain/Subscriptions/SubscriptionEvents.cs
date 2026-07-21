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
