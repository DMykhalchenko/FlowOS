// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Platform;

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
    private readonly List<AcceptedLegalDocument> _acceptedTerms = [];
    private readonly List<SubscriptionInvoice> _invoices = [];
    private readonly List<SubscriptionCharge> _charges = [];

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

    // #5985/DEC-140 — an operator paused the retry schedule. Non-null while held. Deliberately does NOT
    // clear NextChargeAt: the value already recorded by RecordChargeFailure's own arming logic stays exactly
    // where it was, so RestartDunning has nothing to reconstruct — "resumes with the same DunningAttempt, no
    // reset" is then just un-blocking the sweep query rather than re-deriving a schedule. The sweep itself
    // (ISubscriptionRepository.FindDueForChargeAsync) excludes any row with this set.
    public DateTimeOffset? DunningHeldAt { get; private set; }

    // #5985/DEC-140 — an operator has extended this subscription's trial. Once true, ExtendTrial refuses:
    // the DEC's "once per subscription" limit is enforced here, not only by hiding the UI key after use.
    public bool TrialExtended { get; private set; }

    public const int MaxGraceDays = 7;

    // DEC-320 (D37-K-S1) — the one «відстрочка» of a case of non-payment: up to 7 days, with a reason. GraceUntil is the day the grace ends
    // (kept after it lapses, so the page can say it was given); GraceGrantedInCase is what makes it ONE per case — set by GrantGrace, cleared
    // when a payment recovers the subscription (Activate, Renew, RecordCompedRenewal, an operator grant), which is where a case ends.
    public DateTimeOffset? GraceUntil { get; private set; }

    public bool GraceGrantedInCase { get; private set; }

    // DEC-415 — the operator took Pro back by hand. A grace answers a lapse for NON-PAYMENT and a payment answers a debt; neither undoes
    // this, only a new grant does (D34-S2 owner answer, 2026-11-26; #12386, owner 2026-12-08).
    public bool SuspendedByOperator { get; private set; }

    // The card-on-file to charge (#3180b). Null during the no-card trial (owner ruling: a trial starts
    // with no card, the convert-CTA collects it); a confirmed method is the precondition for auto-renewal.
    public BillingPaymentMethodId? PaymentMethodId { get; private set; }

    // #11972 — the period a subject chose when it bought Pro while Pro was live (owner, 02.12: «якщо Pro діє, його можна
    // продовжити»). Set by BeginExtension and cleared by CompleteExtension when the capture succeeds. The period is not
    // applied before the money arrives, so an abandoned checkout never changes what the next renewal charges.
    // #12368 — it holds the LAST checkout opened, so it is not what a success grants: the paid order carries its own period,
    // and this is read only for an order issued before it did.
    public BillingPeriod? PendingExtensionPeriod { get; private set; }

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

    // #12756 — the consenting buyer's analytics visitor of the newest hosted checkout; all null when there is none, and once it is paid.
    public string? CheckoutOrderId { get; private set; }

    public string? CheckoutClientId { get; private set; }

    public string? CheckoutSessionId { get; private set; }

    public bool CheckoutAdConsent { get; private set; }

    public PlatformActorId? CheckoutBuyerId { get; private set; }

    // The acquirer's OWN reference for the in-flight charge above (#5192) — Monobank's invoiceId, which does
    // not exist until the acquirer answers and so cannot be part of BeginCharge (that mints and persists
    // PendingChargeOrderId BEFORE the POST, for the crash-retry rule). A SECOND, later write onto the same
    // marker, recorded by RecordAcquirerReference once the acquirer's response is in hand, and cleared with
    // the rest of the marker. Null on every LiqPay charge (LiqPay re-queries by OUR order id, not its own)
    // and on any Monobank charge armed before this shipped — that row's stuck-charge recovery still refuses,
    // deliberately, rather than guessing an id nobody recorded.
    public string? PendingChargeAcquirerReference { get; private set; }

    // #4537 — a percentage reduction off SubscriptionPlanPricing's list price; a 100% discount is a comp
    // (entitled, never charged). Null means "no discount, pay list price". See SubscriptionDiscount for why
    // this is Platform-only vocabulary, distinct from Booking/Payments' client-facing Discount concept.
    public SubscriptionDiscount? Discount { get; private set; }

    // #6036 — who signs the licence contract and every period Акт, captured ONCE per subscription rather
    // than per document: DocumentSigningRequest.Request's own Signer parameter is a per-request SNAPSHOT of
    // whatever this reads at the moment a request is opened, not a live reference to it — #4507's own
    // acceptance criterion ("who signs is not always the person paying... the flow must ask WHO is signing")
    // is why this is a distinct field rather than derived from FlowOSUser, which carries no legal name at
    // all (DEC-126: the account key is the phone). Null until set — the outbox handlers that open a signing
    // request refuse to proceed without it rather than opening one with placeholder data.
    public SigningIdentity? SignerIdentity { get; private set; }

    // #4890 — the offer editions the buyer accepted, and when. A purchase of a public offer IS the
    // acceptance of it, so without these three the договір exists and its evidence does not: nothing could
    // say WHICH edition a given buyer agreed to, which the offer's own "the edition in force at the time of
    // payment governs" clause makes unenforceable. Null/empty on any subscription created by a path that is
    // not a purchase (the grandfather backfill, an operator-started trial) — that is an honest absence, not
    // a gap to backfill with a guess.
    //
    // #5364 — this is now the acceptance history across EVERY contract this subscription has had, not the
    // one contract it used to be able to have. Each entry names the order it was accepted under
    // (AcceptedLegalDocument.AcceptanceOrderId); the three scalars below point at the CURRENT one.
    // CurrentAcceptedTerms is what "which offer does this subscriber hold" means — read that, not this.
    public IReadOnlyList<AcceptedLegalDocument> AcceptedTerms => _acceptedTerms.AsReadOnly();

    // The editions governing the contract in force right now. Empty when nothing was ever accepted (the
    // grandfather backfill, an operator-started trial) — an honest absence, same as before.
    public IReadOnlyList<AcceptedLegalDocument> CurrentAcceptedTerms =>
        TermsAcceptanceOrderId is { } order
            ? _acceptedTerms.Where(d => d.AcceptanceOrderId == order).ToList().AsReadOnly()
            : [];

    public DateTimeOffset? TermsAcceptedAt { get; private set; }

    // The provider order_id the accepting payment settles under — the "каким платежом" half of the record.
    // Carried as text, matching PendingChargeOrderId, and NOT cleared when the charge resolves: the pending
    // marker is lifecycle state, this is evidence.
    public string? TermsAcceptanceOrderId { get; private set; }

    // #5163 — invoices issued for the no-acquirer, bank-transfer settlement path (ADR-0020). Distinct from
    // the acquirer's ChargeInitiatedAt/PendingChargeOrderId markers: an invoice has no signature and no
    // callback, only a later human-attested ConfirmInvoiceSettlement.
    public IReadOnlyList<SubscriptionInvoice> Invoices => _invoices.AsReadOnly();

    public IReadOnlyList<SubscriptionCharge> Charges => _charges.AsReadOnly();

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    /// <summary>#12756 — keeps the visitor of the checkout being opened; a newer checkout replaces it, one without consent clears it.</summary>
    public void RecordCheckoutVisitor(string orderId, CheckoutVisitor? visitor, PlatformActorId buyer)
    {
        ForgetCheckoutVisitor();
        // The values come from the browser's cookies: one that does not fit its column is dropped, never a reason to refuse the purchase.
        if (visitor is not { } seen || string.IsNullOrWhiteSpace(seen.ClientId) || seen.ClientId.Length > CheckoutVisitor.MaxIdLength
            || seen.SessionId?.Length > CheckoutVisitor.MaxIdLength)
            return;

        CheckoutOrderId = orderId;
        CheckoutClientId = seen.ClientId;
        CheckoutSessionId = seen.SessionId;
        CheckoutAdConsent = seen.AdConsent;
        CheckoutBuyerId = buyer;
    }

    /// <summary>#12756 — the checkout <paramref name="orderId"/> was paid: says so once, with its visitor, and forgets the visitor.</summary>
    public void CompleteCheckout(string orderId, Money amount, DateTimeOffset now)
    {
        if (orderId != CheckoutOrderId || CheckoutClientId is not { } clientId)
            return;

        _domainEvents.Add(new SubscriptionCheckoutPaid(Id, Subject, orderId, amount.Kopecks, clientId, CheckoutSessionId, CheckoutAdConsent, now));
        ForgetCheckoutVisitor();
    }

    public void ForgetCheckoutVisitor()
    {
        CheckoutOrderId = null;
        CheckoutClientId = null;
        CheckoutSessionId = null;
        CheckoutAdConsent = false;
        CheckoutBuyerId = null;
    }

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

    // DEC-415 (#10646) — the operator brings a subject to Pro without a payment: a new row, already Active and carrying a full comp
    // (100% discount with the reason), so the billing scheduler renews it through RecordCompedRenewal and never charges it.
    public static Subscription StartGranted(
        SubscriptionSubject subject, SubscriptionPlan plan, BillingPeriod period, DateTimeOffset now, string reason, int? validForPeriods)
    {
        var subscription = new Subscription(SubscriptionId.New(), subject, plan, now) { Period = period };
        subscription.ApplyOperatorGrant(now, reason, validForPeriods);
        return subscription;
    }

    // DEC-415 — an existing row (Trialing, PastDue, Suspended, Cancelled, or an Active paying one) is brought to Active with a full comp.
    // Refused when it is already Active AND comped (there is nothing to grant), and while a charge is in flight (#12065): a comp
    // cannot take the charge's callback — Renew and RecordChargeFailure refuse a comped row — so it would be retried forever and
    // money it captured recorded nowhere. The operator grants once the callback has resolved the charge.
    public void GrantByOperator(DateTimeOffset now, string reason, int? validForPeriods)
    {
        if (Status == SubscriptionStatus.Active && Discount is { IsFullComp: true })
            throw new InvalidOperationException("platform.subscription.already_granted");
        if (ChargeInitiatedAt is not null)
            throw new InvalidOperationException("platform.subscription.charge_already_in_flight");

        ApplyOperatorGrant(now, reason, validForPeriods);
    }

    // DEC-415 — the operator takes Pro back. Data and the comp record are kept; the same page can grant again. Unlike Suspend (dunning exhausted),
    // a Trialing row may be suspended too. Refused while a charge is in flight (#12082), as GrantByOperator is: no transition takes a
    // Renewal callback on a Suspended row, so money the charge captured would be recorded nowhere. The operator suspends once the
    // callback has resolved the charge.
    public void SuspendByOperator(DateTimeOffset now)
    {
        if (Status is not (SubscriptionStatus.Trialing or SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (ChargeInitiatedAt is not null)
            throw new InvalidOperationException("platform.subscription.charge_already_in_flight");

        Status = SubscriptionStatus.Suspended;
        SuspendedByOperator = true;
        NextChargeAt = null;
        ClearInFlightCharge();
        _domainEvents.Add(new SubscriptionSuspended(Id, Subject, now));
    }

    // DEC-415 (#12388) — the operator lifts their own suspension without a comp. The row returns by what is left of it: paid time ahead → Active with the
    // charge re-armed for its end; else a trial still running → Trialing (its convert-charge is driven by TrialEndsAt); else Suspended with the operator's flag
    // cleared (PastDue would grant Pro — dunning grace), which grants no Pro but lets a purchase and an invoice confirmation go through. No discount is created. Only a row an operator suspended can be lifted.
    public void LiftOperatorSuspension(DateTimeOffset now)
    {
        if (Status != SubscriptionStatus.Suspended || !SuspendedByOperator)
            throw new InvalidOperationException("platform.subscription.not_suspended_by_operator");

        SuspendedByOperator = false;
        if (CurrentPeriodEndsAt is { } paidUntil && paidUntil > now)
        {
            Status = SubscriptionStatus.Active;
            NextChargeAt = paidUntil;
        }
        else if (TrialEndsAt is { } trialEnds && trialEnds > now)
        {
            Status = SubscriptionStatus.Trialing;
        }

        _domainEvents.Add(new SubscriptionSuspensionLifted(Id, Subject, Status, now));
    }

    private void ApplyOperatorGrant(DateTimeOffset now, string reason, int? validForPeriods)
    {
        // Validates the reason and the periods before anything moves.
        var comp = SubscriptionDiscount.Create(100, reason, validForPeriods);

        var wasActive = Status == SubscriptionStatus.Active;
        Discount = comp;
        Status = SubscriptionStatus.Active;
        TrialEndsAt = null;
        if (!wasActive || CurrentPeriodEndsAt is not { } ends || ends <= now)
            CurrentPeriodEndsAt = now.AddMonths(Period.Months());

        NextChargeAt = CurrentPeriodEndsAt;
        CancelledAt = null;
        CancelRequested = false;
        DunningAttempt = 0;
        EndNonPaymentCase();
        SuspendedByOperator = false;
        if (!wasActive)
            _domainEvents.Add(new SubscriptionActivated(Id, Subject, Plan, now));

        _domainEvents.Add(new SubscriptionDiscountGranted(Id, Subject, comp.PercentOff, comp.Reason, comp.RemainingPeriods, now));
    }

    // Payment succeeded (trial converted, past-due recovered, or a lapsed subject resubscribed). Sets the
    // paid period end. Refuses only an already-Active subscription — activating what is active is a caller
    // bug, not an idempotent no-op.
    // paidPeriod is the period of the order that was paid (#12368): the row takes it, whatever a later checkout wrote.
    public void Activate(DateTimeOffset now, DateTimeOffset currentPeriodEndsAt, BillingPeriod? paidPeriod = null)
    {
        if (Status == SubscriptionStatus.Active)
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        RequireNotSuspendedByOperator();

        Period = paidPeriod ?? Period;
        Status = SubscriptionStatus.Active;
        TrialEndsAt = null;
        PendingExtensionPeriod = null;
        CurrentPeriodEndsAt = currentPeriodEndsAt;
        // Arm the first renewal at the paid-period end. Without this an activated subject sits Active with
        // NextChargeAt null, so the renewal sweep (Active + NextChargeAt<=now) never fires and the FIRST
        // renewal after a trial-convert silently never happens (#3212 — a latent hole in shipped 3180a/b).
        NextChargeAt = currentPeriodEndsAt;
        CancelledAt = null;
        CancelRequested = false;
        // #12072 — a payment ends the dunning count with the case, as Renew does: left at the old count, the first failure after a
        // resubscription reached MaxAttempts at once and suspended without the +1d/+3d grace.
        DunningAttempt = 0;
        EndNonPaymentCase();
        ClearInFlightCharge();
        AdvanceDiscountPeriod(now);
        _domainEvents.Add(new SubscriptionActivated(Id, Subject, Plan, now));
    }

    // #11972 — may this subject buy a period now although Pro is live? The owner's rule of 02.12: a trial (with a card or
    // without) or a paid subscription can be extended in advance. Not PastDue (the debt is paid first, ruling 1), not a
    // subscription granted free for good (nothing to extend, ruling 3), and not while a charge is in flight.
    public bool CanExtend(DateTimeOffset now)
        => Status is SubscriptionStatus.Trialing or SubscriptionStatus.Active
           && GrantsPro(now)
           && ChargeInitiatedAt is null
           && Discount is not { IsFullComp: true, RemainingPeriods: null };

    // The trial half of CanExtend, which the surfaces word differently («Оформити Pro» rather than «Продовжити Pro»).
    public bool CanBuyDuringTrial(DateTimeOffset now) => Status == SubscriptionStatus.Trialing && CanExtend(now);

    // #11972 — where a period paid now begins: the end of the live trial or paid period, never earlier than now (ruling 4 of
    // 02.12: the time already paid for is not thrown away). Every other state starts now.
    public DateTimeOffset NextPeriodStart(DateTimeOffset now)
    {
        var currentEnd = Status switch
        {
            SubscriptionStatus.Trialing => TrialEndsAt,
            SubscriptionStatus.Active => CurrentPeriodEndsAt,
            _ => null,
        };
        return currentEnd is { } end && end > now ? end : now;
    }

    // #11972 — the purchase of a period while Pro is live. Nothing a subject sees changes until the capture succeeds:
    // the period is only remembered.
    public void BeginExtension(BillingPeriod period, DateTimeOffset now)
    {
        if (!CanExtend(now))
            throw new InvalidOperationException("platform.subscription.invalid_transition");

        PendingExtensionPeriod = period;
    }

    // #11972 — the capture of an extension succeeded. The new period starts where the current one ends at THIS moment
    // (the trial end, or CurrentPeriodEndsAt), never earlier than now: if a renewal or the trial conversion landed while
    // the checkout was open, both periods are paid and both are kept. The next charge moves to the new end, and a
    // scheduled cancellation is removed — the subject has just paid to stay (ruling 2).
    public void CompleteExtension(DateTimeOffset now, BillingPeriod? paidPeriod = null)
    {
        if (Status is not (SubscriptionStatus.Trialing or SubscriptionStatus.Active))
            throw new InvalidOperationException("platform.subscription.invalid_transition");

        var period = paidPeriod ?? PendingExtensionPeriod ?? Period;
        var newEnd = NextPeriodStart(now).AddMonths(period.Months());
        Period = period;
        PendingExtensionPeriod = null;

        if (Status == SubscriptionStatus.Trialing)
        {
            Activate(now, newEnd);
            return;
        }

        CurrentPeriodEndsAt = newEnd;
        NextChargeAt = newEnd;
        CancelRequested = false;
        _domainEvents.Add(new SubscriptionExtended(Id, Subject, period, newEnd, now));
    }

    // #5364 — a LAPSED subject buys again. Suspend/ExpireTrial already promise the row is "data preserved,
    // reactivatable" and Activate already accepts "a lapsed subject resubscribed"; the only thing missing was
    // the way back IN, because StartSubscriptionPurchaseHandler refused outright whenever a row existed. A
    // subject with a Suspended, Cancelled, or trial-expired row therefore had no path to Pro on any surface.
    //
    // It lands on SUSPENDED, deliberately, and NOT on a fresh bridge trial the way StartTrial does for a
    // brand-new subject. A bridge trial grants Pro for its length, and a lapsed row can be re-armed as often
    // as the subject likes — so re-entering the trial would hand out unlimited free Pro a day at a time,
    // which the one-shot new-subject case cannot do. Suspended grants nothing (GrantsPro is false), which
    // leaves the CAPTURE callback as the only thing that can turn Pro back on — the same single door every
    // other activation goes through. Cancelled is included for a second, mechanical reason: AttachPaymentMethod
    // refuses a Cancelled row outright, so a resubscription that left the status alone would take the money
    // and then silently fail to attach the card.
    public void BeginResubscription(BillingPeriod period, DateTimeOffset now)
    {
        if (GrantsPro(now))
            throw new InvalidOperationException("platform.subscription.already_exists");
        RequireNotSuspendedByOperator();
        // #12369 — the marker is the only thing that ties the unanswered charge to this row, and a second checkout would take the money twice.
        if (ChargeInitiatedAt is not null)
            throw new InvalidOperationException("platform.subscription.charge_already_in_flight");

        Status = SubscriptionStatus.Suspended;
        Period = period;
        TrialEndsAt = null;
        PendingExtensionPeriod = null;
        CurrentPeriodEndsAt = null;
        CancelledAt = null;
        CancelRequested = false;
        NextChargeAt = null;
        // #12072 — a resubscription starts a new relationship; the old case's failed attempts are not carried into it.
        DunningAttempt = 0;
        EndNonPaymentCase();
        ClearInFlightCharge();
        _domainEvents.Add(new SubscriptionResubscriptionStarted(Id, Subject, Plan, period, now));
    }

    private void RequireNotSuspendedByOperator()
    {
        if (SuspendedByOperator)
            throw new InvalidOperationException("platform.subscription.suspended_by_operator");
    }

    // #12369 — the acquirer confirms money that no transition of this row can take (cancelled meanwhile, and the like). Nothing changes;
    // the event is the durable record of what was paid and not granted.
    public void RecordUnappliedPayment(string orderId, BillingChargePurpose purpose, DateTimeOffset now)
        => _domainEvents.Add(new SubscriptionPaymentUnapplied(Id, Subject, orderId, purpose, Status, now));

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
        // #12071 — a cancelled row owes nothing, so the operator's hold on its non-payment ends here too.
        DunningHeldAt = null;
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
        PendingExtensionPeriod = null;
        NextChargeAt = null;
        // A failed trial-conversion charge (Smith ruling A: no paid grace for a never-paid card) lands here
        // too, so resolve its in-flight marker (#3212).
        ClearInFlightCharge();
        _domainEvents.Add(new SubscriptionTrialExpired(Id, Subject, now));
    }

    // #12093 / DEC-429 — the renewal is due and the card on file can no longer be charged (revoked, its token erased: an account deletion
    // does it, #12068). Pro ends the way a trial without a card ends (ExpireTrial): Suspended, nothing charged, data preserved, a new card
    // and a purchase bring it back. No extra grace — the period already paid is the grace. Refused before the paid period's end, while a
    // charge is in flight, and for a full comp, which never needs a card.
    public void EndWithoutCard(DateTimeOffset now)
    {
        if (Status is not (SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (ChargeInitiatedAt is not null)
            throw new InvalidOperationException("platform.subscription.charge_already_in_flight");
        if (Discount is { IsFullComp: true })
            throw new InvalidOperationException("platform.subscription.comped_subscription_no_charge");
        if (Status == SubscriptionStatus.Active && CurrentPeriodEndsAt is { } paidUntil && now < paidUntil)
            throw new InvalidOperationException("platform.subscription.period_not_ended");

        Status = SubscriptionStatus.Suspended;
        NextChargeAt = null;
        CancelRequested = false;
        _domainEvents.Add(new SubscriptionEndedWithoutCard(Id, Subject, now));
    }

    // #12093 / DEC-429 — the date Pro will end because the card on record can no longer be charged, while there is still time to act;
    // null when there is no such date. Whether the card is chargeable is BillingPaymentMethod's fact, so the caller supplies it. No card on
    // record at all is not this state (a trial before buying, an operator's grant); nor is a scheduled cancellation or a full comp.
    public DateTimeOffset? EndsForLackOfCardAt(bool cardChargeable, DateTimeOffset now)
    {
        if (cardChargeable || PaymentMethodId is null || CancelRequested || ChargeInitiatedAt is not null || Discount is { IsFullComp: true })
            return null;

        var end = Status switch
        {
            SubscriptionStatus.Active => CurrentPeriodEndsAt,
            SubscriptionStatus.Trialing => TrialEndsAt,
            _ => null,
        };
        return end > now ? end : null;
    }

    // #5985/DEC-140 item 4 — an operator, in the subject's favour, without being asked, gives a trialing
    // subscription more runway. Refuses a second call outright (the DEC's "once" is not merely a UI
    // convention) and caps the length at 14 days — the length of the standard trial itself, so an operator
    // can extend by at most a fresh trial's worth, never invent a longer one.
    public void ExtendTrial(int days, DateTimeOffset now)
    {
        if (Status != SubscriptionStatus.Trialing)
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (TrialExtended)
            throw new InvalidOperationException("platform.subscription.trial_already_extended");
        if (days is < 1 or > 14)
            throw new InvalidOperationException("platform.subscription.trial_extension_days_invalid");
        // #12405 — a first charge in flight was armed on the trial having ended; moving that end would make its failure (ExpireTrial) throw for good.
        if (ChargeInitiatedAt is not null)
            throw new InvalidOperationException("platform.subscription.charge_already_in_flight");

        TrialEndsAt = TrialEndsAt!.Value.AddDays(days);
        TrialExtended = true;
        _domainEvents.Add(new SubscriptionTrialExtended(Id, Subject, days, TrialEndsAt.Value, now));
    }

    // DEC-320 (D37-K-S1) — an operator gives a subscription that is behind on payment ONE «відстрочка» per case of non-payment: PastDue or a
    // lapse for non-payment (Suspended by dunning), 1–7 days. The grace is refused for an operator's own suspension (that is lifted by a grant,
    // not by waiting) and for a second call in the same case — «once» is enforced here, not only by hiding the key. While it runs a Suspended
    // subscription grants Pro again (GrantsPro), and a PastDue one's next retry waits for it to end.
    public void GrantGrace(int days, DateTimeOffset now)
    {
        if (Status is not (SubscriptionStatus.PastDue or SubscriptionStatus.Suspended) || SuspendedByOperator)
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (GraceGrantedInCase)
            throw new InvalidOperationException("platform.subscription.grace_already_granted");
        if (days is < 1 or > MaxGraceDays)
            throw new InvalidOperationException("platform.subscription.grace_days_invalid");

        GraceUntil = now.AddDays(days);
        GraceGrantedInCase = true;
        if (Status == SubscriptionStatus.PastDue && NextChargeAt is { } next && next < GraceUntil)
            NextChargeAt = GraceUntil;

        _domainEvents.Add(new SubscriptionGraceGranted(Id, Subject, days, GraceUntil.Value, now));
    }

    // Where a case of non-payment ends — a payment recovered the subscription, or a lapsed subject began again: the next lapse is a new case.
    private void EndNonPaymentCase()
    {
        GraceUntil = null;
        GraceGrantedInCase = false;
        // #12071 — an operator's dunning hold is put on one case of non-payment and ends with it. Left set, it outlived a payment, a grant or
        // a resubscription, and the charge sweep (which skips held rows) never renewed the Active row again.
        DunningHeldAt = null;
    }

    // A recurring charge succeeded — advance the paid period, arm the next charge, and clear dunning.
    // Distinct from Activate (first activation / trial-convert / resubscribe): Renew is the ongoing
    // success path on a subscription that is already Active or recovering from PastDue.
    public void Renew(
        DateTimeOffset now, DateTimeOffset currentPeriodEndsAt, DateTimeOffset nextChargeAt, BillingPeriod? paidPeriod = null)
    {
        if (Status is not (SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        // A real charge succeeded — a fully-comped subject must go through RecordCompedRenewal instead, so
        // this path can never record a paid renewal for a subject that was never charged.
        if (Discount is { IsFullComp: true })
            throw new InvalidOperationException("platform.subscription.comped_subscription_no_charge");

        Period = paidPeriod ?? Period;
        Status = SubscriptionStatus.Active;
        CurrentPeriodEndsAt = currentPeriodEndsAt;
        NextChargeAt = nextChargeAt;
        DunningAttempt = 0;
        EndNonPaymentCase();
        ClearInFlightCharge();
        AdvanceDiscountPeriod(now);
        _domainEvents.Add(new SubscriptionRenewed(Id, Subject, now, currentPeriodEndsAt));
    }

    // The comp-renewal counterpart to Renew (#4537): the billing period advances and dunning resets exactly
    // as a paid renewal would, but NO charge was ever armed (ChargeInitiatedAt/PendingChargeOrderId stay
    // untouched — they were never set, because the caller must route a full comp here instead of BeginCharge)
    // and the settlement is recorded as zero WITH a reason rather than silently. Refused unless the subject
    // actually holds a full (100%) discount — this is not a general "renew without charging" escape hatch.
    public void RecordCompedRenewal(DateTimeOffset now, DateTimeOffset currentPeriodEndsAt)
    {
        if (Status is not (SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (Discount is not { IsFullComp: true } discount)
            throw new InvalidOperationException("platform.subscription.comp_requires_full_discount");

        Status = SubscriptionStatus.Active;
        CurrentPeriodEndsAt = currentPeriodEndsAt;
        NextChargeAt = currentPeriodEndsAt;
        DunningAttempt = 0;
        EndNonPaymentCase();
        AdvanceDiscountPeriod(now);
        _domainEvents.Add(new SubscriptionRenewedWithoutCharge(
            Id, Subject, now, currentPeriodEndsAt, Money.FromKopecks(0), discount.Reason));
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
        // #11972 (review of #11985) — a renewal that was in flight while an extension completed: the time is already paid ahead, so
        // its failure is not a debt. The charge is resolved and nothing else changes; the next charge stays at the extended end.
        if (Status == SubscriptionStatus.Active && CurrentPeriodEndsAt is { } paidUntil && paidUntil > now)
        {
            ClearInFlightCharge();
            return;
        }

        if (Status is not (SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (policy.MaxAttempts <= 0 || policy.RetryDelays.Count < policy.MaxAttempts - 1)
            throw new InvalidOperationException("platform.subscription.dunning_schedule_invalid");
        // A fully-comped subject is never billed, so it can never fail a charge — this is the failure mode
        // the comp mechanism exists to rule out: an exempt subject suspended for "non-payment" it never owed.
        if (Discount is { IsFullComp: true })
            throw new InvalidOperationException("platform.subscription.comped_subscription_no_charge");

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

    // #5985/DEC-140 — an operator asks the scheduler to try again right now, instead of waiting for the
    // policy's own retry delay. Refuses while a charge is already in flight (the same guard BeginCharge
    // itself enforces, read here first so the refusal names the actual precondition rather than surfacing
    // as BeginCharge's own guard later, off a sweep the operator did not initiate) — this only re-arms
    // NextChargeAt, it does not call the acquirer directly, so the normal sweep/BeginCharge/webhook path is
    // still the only place a charge is ever issued.
    public void RequestImmediateChargeRetry(DateTimeOffset now)
    {
        if (Status is not (SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (ChargeInitiatedAt is not null)
            throw new InvalidOperationException("platform.subscription.charge_already_in_flight");
        if (DunningHeldAt is not null)
            throw new InvalidOperationException("platform.subscription.dunning_held");

        NextChargeAt = now;
        _domainEvents.Add(new SubscriptionChargeRetryRequested(Id, Subject, now));
    }

    // #5985/DEC-140 item 5 — an operator pauses the automatic retry schedule. Reversible by design: nothing
    // here is a terminal state, and NextChargeAt is deliberately left untouched (see its own held-marker
    // sibling above) so RestartDunning has an exact schedule to un-pause rather than a fresh one to invent.
    public void StopDunning(DateTimeOffset now)
    {
        if (Status != SubscriptionStatus.PastDue)
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (DunningHeldAt is not null)
            throw new InvalidOperationException("platform.subscription.dunning_already_held");

        DunningHeldAt = now;
        _domainEvents.Add(new SubscriptionDunningStopped(Id, Subject, now));
    }

    // The mirror of StopDunning: resumes the SAME schedule at the SAME DunningAttempt, no reset — restoring
    // is simply clearing the hold marker, because stopping never touched NextChargeAt or DunningAttempt in
    // the first place.
    public void RestartDunning(DateTimeOffset now)
    {
        if (DunningHeldAt is null)
            throw new InvalidOperationException("platform.subscription.dunning_not_held");

        DunningHeldAt = null;
        _domainEvents.Add(new SubscriptionDunningRestarted(Id, Subject, DunningAttempt, now));
    }

    // #4890 — records what the buyer accepted, at the moment they submit the purchase. Deliberately a
    // separate call from StartTrial rather than a parameter on it: only the PURCHASE path has an offer to
    // accept and an order to accept it under, while the grandfather backfill and any operator-started trial
    // legitimately have neither, and folding it into StartTrial would force those callers to invent one.
    //
    // #5364 — the resubscribe path this guard was written for now exists, and the decision it demanded is:
    // KEEP BOTH. Each acceptance is stamped with the order that concluded it and APPENDED; the scalars move
    // forward to name the current contract. Overwriting was never an option — a subject who lapses and comes
    // back six months later may be accepting a NEWER offer edition, and the first buyer's evidence of what
    // THEY agreed to is not ours to destroy on their way back in.
    //
    // Re-accepting under the SAME order is still refused: that is not a new contract, it is the same one
    // recorded twice, and the second write could only disagree with the first.
    public void RecordTermsAcceptance(
        IReadOnlyCollection<AcceptedLegalDocument> documents, string orderId, DateTimeOffset now, PlatformActorId? acceptedBy = null)
    {
        if (documents.Count == 0)
            throw new InvalidOperationException("platform.subscription.accepted_terms_required");
        if (documents.Select(d => d.Kind).Distinct().Count() != documents.Count)
            throw new InvalidOperationException("platform.subscription.accepted_terms_duplicate_kind");
        if (string.IsNullOrWhiteSpace(orderId))
            throw new InvalidOperationException("platform.subscription.charge_order_required");
        if (_acceptedTerms.Any(d => d.AcceptanceOrderId == orderId))
            throw new InvalidOperationException("platform.subscription.terms_already_accepted");

        // A loop, not a lambda: a closure holding the person's id reads to the person-reference scan as a type that stores one.
        var accepted = new List<AcceptedLegalDocument>(documents.Count);
        foreach (var document in documents)
            accepted.Add(document.UnderContract(orderId, now, acceptedBy));
        _acceptedTerms.AddRange(accepted);
        TermsAcceptedAt = now;
        TermsAcceptanceOrderId = orderId;
        _domainEvents.Add(new SubscriptionTermsAccepted(Id, Subject, accepted, orderId, now));
    }

    // #5163 — records that an invoice was sent for bank-transfer settlement, outside any acquirer
    // (ADR-0020: no signature, no callback, no synchronous response — the money moves outside any API
    // this platform touches). Refuses a second open invoice: one must be confirmed before another is
    // issued, so there is never more than one pending settlement fact to resolve.
    public SubscriptionInvoiceId IssueInvoice(string reference, long amountKopecks, DateTimeOffset now, BillingPeriod? period = null)
    {
        if (_invoices.Any(i => i.Status == SubscriptionInvoiceStatus.Issued))
            throw new InvalidOperationException("platform.subscription.invoice_already_open");

        // #12376 — the invoice carries the period its amount was priced for; the row takes it only when the money is confirmed.
        var invoicedPeriod = period ?? Period;
        var invoice = SubscriptionInvoice.Issue(reference, amountKopecks, invoicedPeriod, now);
        _invoices.Add(invoice);
        _domainEvents.Add(new SubscriptionInvoiceIssued(Id, Subject, invoice.Id, reference, amountKopecks, invoicedPeriod, now));
        return invoice.Id;
    }

    // #5163 — the settlement fact: a human attests the invoice's money arrived. This ONLY marks the
    // invoice itself confirmed (refusing a repeat confirmation via SubscriptionInvoice.Confirm's own
    // guard) — the caller is responsible for then driving Activate/Renew through the SAME door the
    // acquirer's ReconcileBillingWebhookHandler uses, so this path can never grant Pro through a second
    // mechanism. Kept as two calls (like ReconcileBillingWebhookHandler's AttachPaymentMethod+Activate)
    // rather than one, so the period-end computation stays the caller's, not duplicated here.
    public BillingPeriod ConfirmInvoiceSettlement(SubscriptionInvoiceId invoiceId, string confirmedBy, DateTimeOffset now)
    {
        var invoice = _invoices.FirstOrDefault(i => i.Id == invoiceId)
            ?? throw new InvalidOperationException("platform.subscription.invoice_not_found");

        invoice.Confirm(confirmedBy, now);
        _domainEvents.Add(new SubscriptionInvoiceSettlementConfirmed(Id, Subject, invoiceId, confirmedBy, now));
        return invoice.Period;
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
        // A fully-comped subject must never reach the acquirer (#4537) — the caller's job is
        // RecordCompedRenewal instead. This is a backstop against an application-layer bug routing a comp
        // through the normal charge path, not the primary enforcement (the handler branches first).
        if (Discount is { IsFullComp: true })
            throw new InvalidOperationException("platform.subscription.comped_subscription_no_charge");

        ChargeInitiatedAt = now;
        PendingChargeOrderId = orderId;
        _domainEvents.Add(new SubscriptionChargeInitiated(Id, Subject, orderId, purpose, now));
    }

    // Records the acquirer's OWN reference for the charge BeginCharge already armed (#5192). Refused with no
    // charge in flight — the reference would have nothing to attach to — so a caller can only reach this
    // after BeginCharge, never instead of it.
    public void RecordAcquirerReference(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
            throw new InvalidOperationException("platform.subscription.charge_acquirer_reference_required");
        if (ChargeInitiatedAt is null)
            throw new InvalidOperationException("platform.subscription.no_charge_in_flight");

        PendingChargeAcquirerReference = reference;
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
        // DEC-320 — a lapse for non-payment gives access back for the days of the grace; an operator's own suspension does not (D34-S2).
        SubscriptionStatus.Suspended => !SuspendedByOperator && GraceUntil is { } until && now <= until,
        _ => false,
    };

    // #7583 — the date the space is shown as «відстрочка до …»: the running grace of the open case, null once it passed, the case ended or the
    // operator suspended the row.
    public DateTimeOffset? RunningGraceUntil(DateTimeOffset now) =>
        Status is SubscriptionStatus.PastDue or SubscriptionStatus.Suspended && !SuspendedByOperator && GraceUntil is { } until && now <= until
            ? until
            : null;

    // The tier-rank sibling of GrantsPro (#4476) — same status logic (a subscription must currently be
    // granting access at all), plus a price-rank check on Plan via SubscriptionTierRank rather than the
    // enum's own ordinal. GrantsPro's callers are untouched: this is a new capability, not a replacement.
    public bool GrantsAtLeast(SubscriptionPlan minimumTier, DateTimeOffset now)
        => GrantsPro(now) && SubscriptionTierRank.IsAtLeast(Plan, minimumTier);

    // Grants (or replaces) a percentage discount off the list price — a 100% discount is a comp (#4537).
    // Refused only on a Cancelled subscription: a subject who has left has nothing left to discount. Callers
    // (an admin-only Application command) supply the validated reason/period; SubscriptionDiscount.Create
    // enforces the value's own invariants. A comp is refused while a charge is in flight, for the reason GrantByOperator gives
    // (#12065); a partial discount is not — the callback still renews a partly discounted row.
    public void GrantDiscount(int percentOff, string reason, int? validForPeriods, DateTimeOffset now)
    {
        if (Status == SubscriptionStatus.Cancelled)
            throw new InvalidOperationException("platform.subscription.invalid_transition");

        var discount = SubscriptionDiscount.Create(percentOff, reason, validForPeriods);
        if (discount.IsFullComp && ChargeInitiatedAt is not null)
            throw new InvalidOperationException("platform.subscription.charge_already_in_flight");

        Discount = discount;
        _domainEvents.Add(new SubscriptionDiscountGranted(Id, Subject, Discount.Value.PercentOff, Discount.Value.Reason, Discount.Value.RemainingPeriods, now));
    }

    // An operator ends a discount before it ran out on its own — distinct from AdvanceDiscountPeriod's own
    // expiry, which fires when a period-limited discount's counter reaches zero.
    public void RemoveDiscount(DateTimeOffset now)
    {
        if (Discount is null)
            throw new InvalidOperationException("platform.subscription.no_discount_to_remove");

        Discount = null;
        _domainEvents.Add(new SubscriptionDiscountRemoved(Id, Subject, now));
    }

    // #6036 — sets (or corrects) who signs on this subject's behalf. Settable more than once, deliberately:
    // an authorized representative can change, and this is the CURRENT identity a future Request() call
    // snapshots — it is not itself evidence of what a past document was signed under (the request's own
    // immutable Signer is). Refused on a Cancelled subscription for the same reason GrantDiscount is: there
    // is nothing left here to sign for.
    public void SetSignerIdentity(SigningIdentity identity, DateTimeOffset now)
    {
        if (Status == SubscriptionStatus.Cancelled)
            throw new InvalidOperationException("platform.subscription.invalid_transition");
        if (string.IsNullOrWhiteSpace(identity.FullName))
            throw new InvalidOperationException("platform.subscription.signer_name_required");
        if (!Enum.IsDefined(identity.Role))
            throw new InvalidOperationException("platform.subscription.signer_role_required");

        SignerIdentity = identity;
        _domainEvents.Add(new SubscriptionSignerIdentitySet(Id, Subject, identity.FullName, identity.Role, now));
    }

    // Counts down a period-limited discount every time a paid period actually advances (Activate/Renew/
    // RecordCompedRenewal) so a promo/partner rate self-expires rather than persisting forever. An
    // indefinite discount (RemainingPeriods null — the related-party comp case) is untouched.
    private void AdvanceDiscountPeriod(DateTimeOffset now)
    {
        if (Discount is not { RemainingPeriods: { } remaining } discount)
            return;

        if (remaining <= 1)
        {
            Discount = null;
            _domainEvents.Add(new SubscriptionDiscountExpired(Id, Subject, now));
        }
        else
        {
            Discount = discount with { RemainingPeriods = remaining - 1 };
        }
    }

    // Resolves the in-flight-charge marker. Called by every terminal transition (Renew/Activate/
    // RecordChargeFailure/ExpireTrial, and Cancel/Suspend) so the row becomes sweep-eligible again once its
    // charge is done. Exactly-once application is guaranteed by the (order_id,status) dedup log, NOT by this
    // flag, so clearing is unconditional — the marker only governs sweep-eligibility.
    /// <summary>#12828 — money the acquirer took under <paramref name="orderId"/>. Saying it twice records one charge.</summary>
    public void RecordCharge(string orderId, BillingChargePurpose purpose, long? amountKopecks, DateTimeOffset now)
        => ChargeOf(orderId, purpose, amountKopecks, now);

    /// <summary>#12828 — the acquirer returned money of that charge. A refund changes neither the status nor the period.</summary>
    public void RecordChargeRefund(string orderId, BillingChargePurpose purpose, long? amountKopecks, long? returnedKopecks, DateTimeOffset now)
        => ChargeOf(orderId, purpose, amountKopecks, now).Refund(returnedKopecks, now);

    private SubscriptionCharge ChargeOf(string orderId, BillingChargePurpose purpose, long? amountKopecks, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(orderId))
            throw new InvalidOperationException("platform.subscription.charge_order_required");

        if (_charges.Find(c => c.OrderId == orderId) is { } known)
        {
            known.KnowAmount(amountKopecks);
            return known;
        }

        var charge = new SubscriptionCharge(orderId, purpose, amountKopecks, now);
        _charges.Add(charge);
        return charge;
    }

    private void ClearInFlightCharge()
    {
        ChargeInitiatedAt = null;
        PendingChargeOrderId = null;
        PendingChargeAcquirerReference = null;
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
