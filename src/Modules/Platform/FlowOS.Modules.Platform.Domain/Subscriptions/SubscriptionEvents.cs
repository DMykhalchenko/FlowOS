// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;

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

// DEC-415 (#12388) — the operator lifted their own suspension; ReturnedTo is the state the row came back to (Active, Trialing, or Suspended — only the operator's flag cleared).
public sealed record SubscriptionSuspensionLifted(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, SubscriptionStatus ReturnedTo, DateTimeOffset At);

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

// #12093 / DEC-429 — the renewal came due and the card on file could not be charged (revoked); the subject lapsed to Suspended, data
// preserved. Distinct from SubscriptionSuspended (dunning: charges were tried and failed) and SubscriptionTrialExpired (never paid).
public sealed record SubscriptionEndedWithoutCard(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At);

// A recurring charge succeeded and the paid period advanced (#3180). CurrentPeriodEndsAt is the new
// period end; a receipt consumer (#334) and revenue metrics (#347) subscribe to this later.
public sealed record SubscriptionRenewed(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At, DateTimeOffset CurrentPeriodEndsAt);
// #11972 — a live Pro was extended in advance: the new period starts where the previous one ended.
public sealed record SubscriptionExtended(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, BillingPeriod Period, DateTimeOffset CurrentPeriodEndsAt, DateTimeOffset At);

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

// #4537 — a discount (percentage off the list price; 100% is a comp) was granted. Overwrites any prior
// discount on this subject. RemainingPeriods is null for an indefinite discount (the Синтез related-party
// case), or a positive count that AdvanceDiscountPeriod decrements on every period advance.
public sealed record SubscriptionDiscountGranted(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, int PercentOff, string Reason,
    int? RemainingPeriods, DateTimeOffset At);

// A discount was removed before it ran out on its own (an operator correction, or the related-party
// relationship ending) — distinct from SubscriptionDiscountExpired, which is the discount's own countdown
// reaching zero.
public sealed record SubscriptionDiscountRemoved(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At);

// A period-limited discount's RemainingPeriods counted down to zero and was cleared — the next charge
// resolves at the full list price again.
public sealed record SubscriptionDiscountExpired(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At);

// A billing period advanced with NO charge attempted, because the subject held a 100% discount (comp) at
// the time (#4537). Amount is always zero UAH, carried explicitly rather than omitted so a settlement/
// revenue consumer never has to special-case "no charge happened" as "nothing to record" — this is a
// settlement of zero WITH a reason, not a silent gap. Distinct from SubscriptionRenewed, which always
// implies a charge attempt succeeded.
// #12756 — a hosted checkout with a consenting buyer was paid; the only consumer counts it in analytics.
public sealed record SubscriptionCheckoutPaid(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, string OrderId, long AmountKopecks,
    string ClientId, string? SessionId, bool AdConsent, DateTimeOffset At);

public sealed record SubscriptionRenewedWithoutCharge(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At,
    DateTimeOffset CurrentPeriodEndsAt, Money Amount, string Reason);

// #5364 — a lapsed subject (Suspended / Cancelled / trial-expired) bought again, re-arming the SAME row at
// the chosen period. It grants nothing on its own: the row lands on Suspended and only the capture callback
// turns Pro back on, so this event announces an intent to pay, never an entitlement.
public sealed record SubscriptionResubscriptionStarted(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, SubscriptionPlan Plan,
    BillingPeriod Period, DateTimeOffset StartedAt);

// The buyer accepted the offer (#4890). Raised once per CONTRACT (#5364 — a resubscription concludes a new
// one and raises this again, carrying only THAT contract's editions), at the moment the purchase is submitted — the act of
// paying IS the acceptance of a public offer, so this carries the exact published editions that were in
// force then, plus the order the payment will settle under, and is the evidence a contract was concluded.
// Nothing consumes it yet; it exists so a settlement/reporting consumer can be added without re-deriving
// the acceptance from the row.
public sealed record SubscriptionTermsAccepted(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject,
    IReadOnlyList<AcceptedLegalDocument> Documents, string OrderId, DateTimeOffset AcceptedAt);

// #5163 — an invoice ("счёт-фактура") was issued for bank-transfer settlement, outside any acquirer
// (ADR-0020). No money has moved yet; SubscriptionInvoiceSettlementConfirmed is the fact that it did.
public sealed record SubscriptionInvoiceIssued(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, SubscriptionInvoiceId InvoiceId,
    string Reference, long AmountKopecks, BillingPeriod Period, DateTimeOffset IssuedAt);

// #5163 — a human attested that an invoice's money arrived. Raised IN ADDITION to whatever the resulting
// Activate/Renew call raises (SubscriptionActivated/SubscriptionRenewed), so a receipt/reporting consumer
// can tell an invoice-funded activation apart from an acquirer one and knows who confirmed it.
public sealed record SubscriptionInvoiceSettlementConfirmed(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, SubscriptionInvoiceId InvoiceId,
    string ConfirmedBy, DateTimeOffset ConfirmedAt);

// #5985/DEC-140 — an operator extended a trial once, in the subject's favour, without being asked. Days is
// what was granted (1-14); NewTrialEndsAt is the resulting date, so a notification consumer needs no second
// read of the aggregate to compose "your trial now ends on <date>".
public sealed record SubscriptionTrialExtended(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, int Days, DateTimeOffset NewTrialEndsAt,
    DateTimeOffset At);

// DEC-320 — an operator gave a subscription behind on payment its one «відстрочка». Days is what was granted (1-7); GraceUntil is the resulting
// date, so a consumer composes «відстрочка до …» without a second read of the aggregate.
public sealed record SubscriptionGraceGranted(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, int Days, DateTimeOffset GraceUntil, DateTimeOffset At);

// #5985/DEC-140 — an operator asked the scheduler to retry a charge right now rather than waiting for the
// policy's own delay. Not itself a charge attempt (that is SubscriptionChargeInitiated, raised later when
// the sweep actually picks the row up) — only the request to bring the next attempt forward.
public sealed record SubscriptionChargeRetryRequested(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At);

// #5985/DEC-140 — an operator paused the automatic retry schedule. Reversible: SubscriptionDunningRestarted
// is the only way out, and nothing about the subject's access changes here (PastDue already means
// core-only, data preserved — stopping dunning does not, by itself, grant or remove anything).
public sealed record SubscriptionDunningStopped(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, DateTimeOffset At);

// #5985/DEC-140 — an operator resumed a previously stopped retry schedule. DunningAttempt is the count the
// schedule resumes AT, carried so a notification/audit consumer can say "attempt N" without a second read
// — and, being unchanged from the value at StopDunning, is the evidence that this is a resume, not a reset.
public sealed record SubscriptionDunningRestarted(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, int DunningAttempt, DateTimeOffset At);

// #6036 — the current signer identity was set or corrected. TaxIdentifier is deliberately NOT carried here
// (unlike SigningIdentity itself): this is an audit-trail event about WHO now signs, not a place to persist
// the more sensitive value a second time outside the aggregate's own column.
//
// #4618 — FullName is directly identifying personal data. A Practitioner subject IS the actor it names
// (Subject.Id is already a PlatformActorId), so it attributes to that account's own export. A Studio
// subject names a representative who may hold no FlowOS account at all (#4507: "a ТОВ needs its director
// or an authorised representative") — there is no export to attribute it to, so it reports UNKNOWN rather
// than guessing at the studio's own account, which would file one person's name under another's export.
public sealed record SubscriptionSignerIdentitySet(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, string FullName, SignerRole Role,
    DateTimeOffset At) : ICarriesPersonalData
{
    public void Describe(IPersonalDataWriter writer)
    {
        var about = Subject.Kind == SubscriptionSubjectKind.Practitioner
            ? PersonalDataSubject.Actor(new PlatformActorId(Subject.Id))
            : default;

        writer.About(about, "platform.subscription_signer_identity")
              .Field("full_name", FullName)
              .Field("role", Role.ToString())
              .Field("set_at", At);
    }
}

// #12369 — money the acquirer took for this subscription that bought nothing. An operator returns it or grants by hand.
public sealed record SubscriptionPaymentUnapplied(
    SubscriptionId SubscriptionId, SubscriptionSubject Subject, string OrderId, BillingChargePurpose Purpose,
    SubscriptionStatus Status, DateTimeOffset ReceivedAt);
