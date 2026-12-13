// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FlowOS.Modules.Platform.Application.Billing;

// The authoritative async result path for platform billing (#3180d). The acquirer POSTs the outcome of a
// hosted capture or a token charge to /platform/billing/callback; this command is the ONLY thing that turns
// that signed, unauthenticated payload into a Subscription/BillingPaymentMethod transition. Server-
// authoritative: the UI never infers billing state, it reads what this writes.
//
// Data+Signature are the raw provider fields exactly as posted — the signature is verified over the raw
// Data before anything is decoded or mutated, so a forged callback cannot move a single row.
public sealed record ReconcileBillingWebhookCommand(string Data, string Signature);

public sealed class ReconcileBillingWebhookHandler
{
    // Dunning POLICY the platform owns (owner ruling 2026-07-22): retry +1d then +3d, suspend on the 3rd
    // failure. The aggregate only counts, arms and transitions — this says by how much. The period ITSELF
    // (how far a success advances CurrentPeriodEndsAt) is no longer a platform-wide constant — DEC-093/#4531
    // made it the subject's own subscription.Period, read per-subscription in ApplyAsync below.
    private static readonly DunningPolicy Dunning = new(MaxAttempts: 3, RetryDelays: [TimeSpan.FromDays(1), TimeSpan.FromDays(3)]);

    private readonly IBillingSignatureVerifier _signature;
    private readonly IBillingCallbackTranslator _callbacks;
    private readonly IBillingTokenHasher _tokenHasher;
    private readonly ISubscriptionRepository _subscriptions;
    private readonly IBillingPaymentMethodRepository _paymentMethods;
    private readonly IBillingCallbackLog _callbackLog;
    private readonly ILogger _logger;

    public ReconcileBillingWebhookHandler(
        IBillingSignatureVerifier signature,
        IBillingCallbackTranslator callbacks,
        IBillingTokenHasher tokenHasher,
        ISubscriptionRepository subscriptions,
        IBillingPaymentMethodRepository paymentMethods,
        IBillingCallbackLog callbackLog,
        ILogger<ReconcileBillingWebhookHandler>? logger = null)
    {
        _signature = signature;
        _callbacks = callbacks;
        _tokenHasher = tokenHasher;
        _subscriptions = subscriptions;
        _paymentMethods = paymentMethods;
        _callbackLog = callbackLog;
        _logger = logger ?? NullLogger<ReconcileBillingWebhookHandler>.Instance;
    }

    public async Task HandleAsync(ReconcileBillingWebhookCommand command, CancellationToken cancellationToken)
    {
        // Reject a forgery BEFORE decoding or touching any row — the signature is the only authentication an
        // unauthenticated webhook has. Then let the acquirer's own adapter translate its payload into the
        // provider-agnostic result the core below works on (#5041).
        if (!await _signature.VerifyAsync(command.Data, command.Signature, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("platform.billing.invalid_signature");

        await ReconcileResultAsync(_callbacks.Translate(command.Data), cancellationToken).ConfigureAwait(false);
    }

    // The reconcile core, shared by the unauthenticated webhook (above, after signature-verify + translate)
    // and the stuck-charge status re-query (#3216 / 3180g). The status re-query is a TRUSTED direct API
    // response to a request WE issued, not an untrusted callback, so it reaches here already translated and
    // WITHOUT a signature step — the (order_id, status) dedup remains the exactly-once guarantee either way,
    // so a status result and a late original callback for the same charge apply exactly one and no-op the
    // other.
    //
    // Nothing below names an acquirer: the outcome arrives classified, and the status word is carried only
    // as the opaque second half of the dedup key. That is what lets a second acquirer ship as an adapter
    // rather than an edit here.
    // #12370 — a callback that loses the row to another writer is applied again against the winner's state.
    public Task ReconcileResultAsync(BillingCallbackResult result, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => ReconcileOnceAsync(result, operatorStep: null, cancellationToken));

    // #12379 — the operator's own word for a charge the acquirer never answered. The step runs inside the attempt, on the row
    // as just loaded, so its refusal and its audit entry commit (or retry) together with the transition.
    internal Task ReconcileOperatorWordAsync(
        BillingCallbackResult result, Action<Subscription> operatorStep, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => ReconcileOnceAsync(result, operatorStep, cancellationToken));

    private async Task ReconcileOnceAsync(
        BillingCallbackResult result, Action<Subscription>? operatorStep, CancellationToken cancellationToken)
    {
        if (!BillingOrderReference.TryParse(result.OrderId, out var order))
            throw new InvalidOperationException("platform.billing.order_unrecognized");

        if (result.Outcome == BillingChargeOutcome.Pending)
            return; // a non-terminal notification — nothing to apply, nothing to dedup.

        var now = DateTimeOffset.UtcNow;

        // #12828 — a refund is its own fact with its own key (the sum, so a second part refund is not a replay of the first).
        var refunded = result.Outcome == BillingChargeOutcome.Refunded || result.RefundedKopecks > 0;
        var refundKey = result.RefundedKopecks is { } sum ? $"refunded:{sum}" : "refunded";
        if (refunded && !await _callbackLog.IsProcessedAsync(result.OrderId, refundKey, cancellationToken).ConfigureAwait(false))
            await RecordRefundAsync(order, result, refundKey, now, cancellationToken).ConfigureAwait(false);

        if (result.Outcome == BillingChargeOutcome.Refunded)
            return;

        // Idempotency: a replay of the same (order_id, status) is a no-op; the unique index backs this up for
        // a replay that races past the check.
        if (await _callbackLog.IsProcessedAsync(result.OrderId, result.StatusKey, cancellationToken).ConfigureAwait(false))
            return;

        // #12379 — an order the operator already recorded as paid has had its period: the bank's late success must not buy a
        // second one. After «did not go through» a late success is still applied, because the money was taken.
        if (operatorStep is null && result.Outcome == BillingChargeOutcome.Success
            && await _callbackLog.IsProcessedAsync(result.OrderId, ResolveUnansweredChargeHandler.WentThroughKey, cancellationToken).ConfigureAwait(false))
        {
            // #12828 — the operator's word carried no sum; the bank's late one does.
            await RecordLateAmountAsync(order, result, now, cancellationToken).ConfigureAwait(false);
            return;
        }

        var subscription = await _subscriptions.FindBySubjectAsync(order.Subject, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            // An operator's word about a charge nobody holds is refused, not acknowledged: there is no bank to answer 200 to.
            if (operatorStep is not null)
                throw new InvalidOperationException("platform.subscription.charge_changed");

            // An orphaned result — no subscription for this subject (a stale/foreign order that still parsed).
            // ACKNOWLEDGE it (dedup + 200) rather than throw, which would 500 the webhook and make the provider
            // retry the doomed callback forever — the out-of-state-callback policy the transitions follow (#3210).
            if (result.Outcome == BillingChargeOutcome.Success)
                _logger.LogError("Billing order {OrderId} was paid but no subscription exists for its subject; nothing was granted.", result.OrderId);

            await _callbackLog.RecordAsync(result.OrderId, result.StatusKey, now, cancellationToken).ConfigureAwait(false);
            await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        operatorStep?.Invoke(subscription);

        await ApplyAsync(order, result, subscription, now, cancellationToken).ConfigureAwait(false);

        // Stage the dedup row and commit everything — the transition, any new payment method, and the dedup
        // row — in ONE SaveChanges (the repositories share the scoped PlatformDbContext). The unique
        // (order_id, status) index makes a concurrent replay roll the whole transaction back rather than
        // transition twice, so the reconcile is atomic and exactly-once.
        await _callbackLog.RecordAsync(result.OrderId, result.StatusKey, now, cancellationToken).ConfigureAwait(false);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // #12828 — recorded and committed on its own: the success it may come with can be a replay that applies nothing.
    private async Task RecordRefundAsync(
        BillingOrderReference order, BillingCallbackResult result, string refundKey, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(order.Subject, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
            _logger.LogError("Billing order {OrderId} was refunded but no subscription exists for its subject.", result.OrderId);
        else
            subscription.RecordChargeRefund(result.OrderId, order.Purpose, result.AmountKopecks, result.RefundedKopecks, now);

        await _callbackLog.RecordAsync(result.OrderId, refundKey, now, cancellationToken).ConfigureAwait(false);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task RecordLateAmountAsync(
        BillingOrderReference order, BillingCallbackResult result, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(order.Subject, cancellationToken).ConfigureAwait(false);
        if (subscription is null || result.AmountKopecks is null)
            return;

        subscription.RecordCharge(result.OrderId, order.Purpose, result.AmountKopecks, now);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // Applies the transition the callback dictates, but NEVER lets an aggregate reject one: a callback that
    // arrives for a subscription that has since moved to an incompatible state (a Cancelled subject's
    // in-flight capture, a renewal for a no-longer-Active subject) is ACKNOWLEDGED — deduped and 200'd by
    // the caller — not thrown. A throw here would 500 the webhook, and because the dedup row is written
    // only after this returns, the provider would retry the same doomed callback forever. So every branch
    // is guarded by the exact precondition the aggregate enforces. An out-of-state FAILURE is a no-op; an
    // out-of-state SUCCESS is money taken, so it is recorded on the subscription and logged (#12369).
    private async Task ApplyAsync(
        BillingOrderReference order, BillingCallbackResult result,
        Subscription subscription, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // #12368 — the length granted is the one the paid order was priced for. Only an order issued before it carried the
        // period falls back to the row.
        var paidMonths = (order.Period ?? subscription.Period).Months();
        var periodEnd = now.AddMonths(paidMonths);
        // #11972 (review of #11985) — a scheduler charge whose success lands AFTER an extension was completed adds its period after
        // the time already paid (NextPeriodStart), never from now: otherwise two charges would buy one period.
        var stackedEnd = subscription.NextPeriodStart(now).AddMonths(paidMonths);

        // #12369 — a failure speaks only about the charge now in flight: the late word of an older order must not clear a newer
        // charge's marker or count against it.
        var isPendingCharge = result.OrderId == subscription.PendingChargeOrderId;

        // #12828 — every success is money taken, whether or not it grants anything below.
        if (result.Outcome == BillingChargeOutcome.Success)
            subscription.RecordCharge(result.OrderId, order.Purpose, result.AmountKopecks, now);

        switch (order.Purpose)
        {
            // The hosted capture IS the first real charge: a success saves the card and converts the trial / recovers
            // past-due / resubscribes a suspended subject. A Cancelled subject cannot attach a card (AttachPaymentMethod
            // refuses it), and a suspension by the operator is not undone by a payment (#12386), so a capture on either falls
            // to the unapplied record below.
            case BillingChargePurpose.Capture when result.Outcome == BillingChargeOutcome.Success
                && subscription.Status != SubscriptionStatus.Cancelled
                && !subscription.SuspendedByOperator:
                await AttachCardAsync(subscription, order.Subject, result, now, cancellationToken).ConfigureAwait(false);
                if (subscription.Status != SubscriptionStatus.Active)
                    subscription.Activate(now, periodEnd, order.Period);
                else
                    subscription.CompleteExtension(now, order.Period); // #12369 — a second paid checkout buys its own period
                subscription.CompleteCheckout(result.OrderId, SubscriptionPlanPricing.PriceFor(order.Subject.Kind, order.Period ?? subscription.Period), now);
                break;

            // #11972 — an extension bought while Pro was live: the new period starts where the current one ends at this moment
            // (CompleteExtension). A failed extension changes nothing: Pro stays as it was.
            case BillingChargePurpose.Extension when result.Outcome == BillingChargeOutcome.Success
                && subscription.Status is SubscriptionStatus.Trialing or SubscriptionStatus.Active:
                await AttachCardAsync(subscription, order.Subject, result, now, cancellationToken).ConfigureAwait(false);
                subscription.CompleteExtension(now, order.Period);
                subscription.CompleteCheckout(result.OrderId, SubscriptionPlanPricing.PriceFor(order.Subject.Kind, order.Period ?? subscription.Period), now);
                break;

            // #12369 — paid after the row left Trialing/Active (trial swept, renewal failed): the period starts now. After a
            // suspension by the operator it is recorded as unapplied instead (DEC-415).
            case BillingChargePurpose.Extension when result.Outcome == BillingChargeOutcome.Success
                && subscription.Status is SubscriptionStatus.PastDue or SubscriptionStatus.Suspended
                && !subscription.SuspendedByOperator:
                await AttachCardAsync(subscription, order.Subject, result, now, cancellationToken).ConfigureAwait(false);
                subscription.Activate(now, periodEnd, order.Period);
                subscription.CompleteCheckout(result.OrderId, SubscriptionPlanPricing.PriceFor(order.Subject.Kind, order.Period ?? subscription.Period), now);
                break;

            // A renewal success advances the paid period; a failure of the pending charge enters dunning. Only an Active
            // or PastDue subscription takes either.
            case BillingChargePurpose.Renewal when subscription.Status
                is SubscriptionStatus.Active or SubscriptionStatus.PastDue:
                if (result.Outcome == BillingChargeOutcome.Success)
                    subscription.Renew(now, stackedEnd, stackedEnd);
                else if (isPendingCharge)
                    subscription.RecordChargeFailure(now, Dunning);
                break;

            // The scheduler's trial-convert token charge (#3212). Success converts the trial to Active; a failure lapses it
            // to Suspended (owner ruling A: a never-paid card earns no paid grace). ExpireTrial's trial-ended precondition
            // holds because the scheduler only fires a conversion charge once TrialEndsAt<=now.
            case BillingChargePurpose.Conversion when subscription.Status == SubscriptionStatus.Trialing:
                if (result.Outcome == BillingChargeOutcome.Success)
                    subscription.Activate(now, stackedEnd);
                else if (isPendingCharge)
                    subscription.ExpireTrial(now);
                break;

            // #11972 (review of #11985) — the conversion was in flight while an extension of the same trial completed and made the
            // row Active. The conversion charge was taken, so its period is granted after the extended one.
            case BillingChargePurpose.Conversion when subscription.Status == SubscriptionStatus.Active
                && result.Outcome == BillingChargeOutcome.Success:
                subscription.Renew(now, stackedEnd, stackedEnd);
                break;

            case var _ when result.Outcome == BillingChargeOutcome.Success:
                subscription.RecordUnappliedPayment(result.OrderId, order.Purpose, now);
                _logger.LogError(
                    "Billing order {OrderId} ({Purpose}) was paid but the subscription {SubscriptionId} is {Status}; nothing was granted.",
                    result.OrderId, order.Purpose, subscription.Id, subscription.Status);
                break;

                // A failed capture or extension (the subject can retry) and an out-of-state failure fall through: no
                // transition, but still deduped so retries are no-ops.
        }
    }

    private async Task AttachCardAsync(
        Subscription subscription, SubscriptionSubject subject, BillingCallbackResult result, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // DEC-429 — the card belongs to whoever started this order. An order from before that was recorded has a saver only where the subject IS a person.
        var savedBy = subscription.AcceptedTerms.FirstOrDefault(d => d.AcceptanceOrderId == result.OrderId)?.AcceptedBy
            ?? (subject.Kind == SubscriptionSubjectKind.Practitioner ? new PlatformActorId(subject.Id) : (PlatformActorId?)null);
        var method = await SavePaymentMethodAsync(subject, savedBy, result, now, cancellationToken).ConfigureAwait(false);
        // A card saved already revoked never replaces the one the subscription has: that one may be another person's and still charging.
        if (method.Status != BillingPaymentMethodStatus.Revoked || subscription.PaymentMethodId is null)
            subscription.AttachPaymentMethod(method.Id, now);
    }

    // Saves the captured card-on-file. Replay-safety is the (order_id, status) dedup's job, not this
    // method's — a replayed capture never reaches here (IsProcessed short-circuits it), so there is no
    // duplicate to guard against and no need to match a prior token. A genuinely new capture of the same
    // card under a new order_id is a new charge and a new row; the newest attached method wins.
    private async Task<BillingPaymentMethod> SavePaymentMethodAsync(
        SubscriptionSubject subject, PlatformActorId? savedBy, BillingCallbackResult result, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(result.CardToken))
            throw new InvalidOperationException("platform.billing.capture_token_missing");

        var tokenHash = _tokenHasher.Hash(result.CardToken);
        var method = BillingPaymentMethod.Save(
            subject, _callbacks.Provider, new RecurringToken(result.CardToken), tokenHash,
            CardDisplayFrom(result), now, savedBy);
        // #12068 — the result can arrive after its saver deleted the account: the erasure has already run, so the card is never usable.
        if (savedBy is { } saver && await _paymentMethods.IsAccountDeletedAsync(saver, cancellationToken).ConfigureAwait(false))
        {
            method.Revoke(now);
            method.EraseToken(now);
        }
        await _paymentMethods.AddAsync(method, cancellationToken).ConfigureAwait(false);
        return method;
    }

    // Placeholders for what the acquirer did not disclose, and nothing more: the tail is stored exactly as
    // the adapter reports it (two digits from LiqPay, four from an acquirer that discloses four) — reshaping
    // it here is how a rule that belonged to one acquirer would quietly truncate the next one's. Expiry is
    // never in a callback and is never guessed; brand is stored raw as the acquirer names it (Platform keeps
    // no card-brand lookup — that lives in the separate Payments context).
    private static CardDisplay CardDisplayFrom(BillingCallbackResult result)
        => new(
            string.IsNullOrWhiteSpace(result.CardBrand) ? "card" : result.CardBrand,
            string.IsNullOrWhiteSpace(result.CardLast) ? "00" : result.CardLast);
}
