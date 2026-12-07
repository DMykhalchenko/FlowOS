// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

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

    public ReconcileBillingWebhookHandler(
        IBillingSignatureVerifier signature,
        IBillingCallbackTranslator callbacks,
        IBillingTokenHasher tokenHasher,
        ISubscriptionRepository subscriptions,
        IBillingPaymentMethodRepository paymentMethods,
        IBillingCallbackLog callbackLog)
    {
        _signature = signature;
        _callbacks = callbacks;
        _tokenHasher = tokenHasher;
        _subscriptions = subscriptions;
        _paymentMethods = paymentMethods;
        _callbackLog = callbackLog;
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
    public async Task ReconcileResultAsync(BillingCallbackResult result, CancellationToken cancellationToken)
    {
        if (!BillingOrderReference.TryParse(result.OrderId, out var order))
            throw new InvalidOperationException("platform.billing.order_unrecognized");

        if (result.Outcome == BillingChargeOutcome.Pending)
            return; // a non-terminal notification — nothing to apply, nothing to dedup.

        // Idempotency: a replay of the same (order_id, status) is a no-op; the unique index backs this up for
        // a replay that races past the check.
        if (await _callbackLog.IsProcessedAsync(result.OrderId, result.StatusKey, cancellationToken).ConfigureAwait(false))
            return;

        var now = DateTimeOffset.UtcNow;

        var subscription = await _subscriptions.FindBySubjectAsync(order.Subject, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            // An orphaned result — no subscription for this subject (a stale/foreign order that still parsed).
            // ACKNOWLEDGE it (dedup + 200) rather than throw, which would 500 the webhook and make the provider
            // retry the doomed callback forever — the out-of-state-callback policy the transitions follow (#3210).
            await _callbackLog.RecordAsync(result.OrderId, result.StatusKey, now, cancellationToken).ConfigureAwait(false);
            await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        await ApplyAsync(order, result, subscription, now, cancellationToken).ConfigureAwait(false);

        // Stage the dedup row and commit everything — the transition, any new payment method, and the dedup
        // row — in ONE SaveChanges (the repositories share the scoped PlatformDbContext). The unique
        // (order_id, status) index makes a concurrent replay roll the whole transaction back rather than
        // transition twice, so the reconcile is atomic and exactly-once.
        await _callbackLog.RecordAsync(result.OrderId, result.StatusKey, now, cancellationToken).ConfigureAwait(false);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // Applies the transition the callback dictates, but NEVER lets an aggregate reject one: a callback that
    // arrives for a subscription that has since moved to an incompatible state (a Cancelled subject's
    // in-flight capture, a renewal for a no-longer-Active subject) is ACKNOWLEDGED — deduped and 200'd by
    // the caller — not thrown. A throw here would 500 the webhook, and because the dedup row is written
    // only after this returns, the provider would retry the same doomed callback forever. So every branch
    // is guarded by the exact precondition the aggregate enforces; an out-of-state callback is a no-op.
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

        switch (order.Purpose)
        {
            // The hosted capture IS the first real charge: a success saves the card and, unless the subject
            // is already Active (a card replacement), converts the trial / recovers past-due / resubscribes
            // a suspended subject to Active. A Cancelled subject cannot attach a card (AttachPaymentMethod
            // refuses it — they must resubscribe first), so an out-of-order capture on one is acknowledged
            // without transitioning rather than looping the provider's retries.
            case BillingChargePurpose.Capture when result.Outcome == BillingChargeOutcome.Success
                && subscription.Status != SubscriptionStatus.Cancelled:
                var methodId = await SavePaymentMethodAsync(order.Subject, result, now, cancellationToken).ConfigureAwait(false);
                subscription.AttachPaymentMethod(methodId, now);
                if (subscription.Status != SubscriptionStatus.Active)
                    subscription.Activate(now, periodEnd, order.Period);
                break;

            // #11972 — an extension bought while Pro was live: save the card, then the new period starts where the current one
            // ends at this moment (CompleteExtension). Only a Trialing or Active row; anything else is acknowledged without a
            // transition, like every out-of-state callback here. A failed extension changes nothing: Pro stays as it was.
            case BillingChargePurpose.Extension when result.Outcome == BillingChargeOutcome.Success
                && subscription.Status is SubscriptionStatus.Trialing or SubscriptionStatus.Active:
                var extensionCard = await SavePaymentMethodAsync(order.Subject, result, now, cancellationToken).ConfigureAwait(false);
                subscription.AttachPaymentMethod(extensionCard, now);
                subscription.CompleteExtension(now, order.Period);
                break;

            // A renewal success advances the paid period; a failure enters dunning. Both accept only an
            // Active or PastDue subscription — a renewal callback for any other state is a late/out-of-order
            // event, acknowledged without transitioning.
            case BillingChargePurpose.Renewal when subscription.Status
                is SubscriptionStatus.Active or SubscriptionStatus.PastDue:
                if (result.Outcome == BillingChargeOutcome.Success)
                    subscription.Renew(now, stackedEnd, stackedEnd);
                else
                    subscription.RecordChargeFailure(now, Dunning);
                break;

            // The scheduler's trial-convert token charge (#3212), Trialing only. Success converts the trial
            // to Active; a failure lapses it to Suspended (owner ruling A: a never-paid card earns no paid
            // grace). ExpireTrial's trial-ended precondition holds because the scheduler only fires a
            // conversion charge once TrialEndsAt<=now.
            case BillingChargePurpose.Conversion when subscription.Status == SubscriptionStatus.Trialing:
                if (result.Outcome == BillingChargeOutcome.Success)
                    subscription.Activate(now, stackedEnd);
                else
                    subscription.ExpireTrial(now);
                break;

            // #11972 (review of #11985) — the conversion was in flight while an extension of the same trial completed and made the
            // row Active. The conversion charge was taken, so its period is granted after the extended one; a failed one changes
            // nothing (the extension already paid).
            case BillingChargePurpose.Conversion when subscription.Status == SubscriptionStatus.Active
                && result.Outcome == BillingChargeOutcome.Success:
                subscription.Renew(now, stackedEnd, stackedEnd);
                break;

                // A failed capture (trial untouched, subject can retry the convert-CTA) and any out-of-state
                // callback fall through here: no transition, but still deduped so retries are no-ops.
        }
    }

    // Saves the captured card-on-file. Replay-safety is the (order_id, status) dedup's job, not this
    // method's — a replayed capture never reaches here (IsProcessed short-circuits it), so there is no
    // duplicate to guard against and no need to match a prior token. A genuinely new capture of the same
    // card under a new order_id is a new charge and a new row; the newest attached method wins.
    private async Task<BillingPaymentMethodId> SavePaymentMethodAsync(
        SubscriptionSubject subject, BillingCallbackResult result, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(result.CardToken))
            throw new InvalidOperationException("platform.billing.capture_token_missing");

        var tokenHash = _tokenHasher.Hash(result.CardToken);
        var method = BillingPaymentMethod.Save(
            subject, _callbacks.Provider, new RecurringToken(result.CardToken), tokenHash,
            CardDisplayFrom(result), now);
        await _paymentMethods.AddAsync(method, cancellationToken).ConfigureAwait(false);
        return method.Id;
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
