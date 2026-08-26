// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Text.Json;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// The authoritative async result path for platform billing (#3180d). LiqPay POSTs the outcome of a hosted
// capture or a token charge to /platform/billing/callback; this command is the ONLY thing that turns that
// signed, unauthenticated payload into a Subscription/BillingPaymentMethod transition. Server-authoritative:
// the UI never infers billing state, it reads what this writes.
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

    // LiqPay terminal statuses this slice acts on. Only these drive a transition; any other value
    // (processing, wait_secure, hold_wait, and post-success events like reversed/expired we do NOT yet
    // handle) is treated as non-final — neither acted on nor deduped, so the eventual terminal callback (a
    // DIFFERENT status, hence a distinct dedup key) still lands, and a reversal is never mis-read as a
    // renewal charge-failure that would wrongly start dunning.
    // Only "success" is unconditionally a paid success. "sandbox" is gated by config (#3211) — see Classify.
    private static readonly HashSet<string> FailureStatuses = new(StringComparer.OrdinalIgnoreCase) { "failure", "error" };

    private readonly IBillingSignatureVerifier _signature;
    private readonly IBillingTokenHasher _tokenHasher;
    private readonly ISubscriptionRepository _subscriptions;
    private readonly IBillingPaymentMethodRepository _paymentMethods;
    private readonly IBillingCallbackLog _callbackLog;
    private readonly BillingReconcileOptions _options;

    public ReconcileBillingWebhookHandler(
        IBillingSignatureVerifier signature,
        IBillingTokenHasher tokenHasher,
        ISubscriptionRepository subscriptions,
        IBillingPaymentMethodRepository paymentMethods,
        IBillingCallbackLog callbackLog,
        BillingReconcileOptions options)
    {
        _signature = signature;
        _tokenHasher = tokenHasher;
        _subscriptions = subscriptions;
        _paymentMethods = paymentMethods;
        _callbackLog = callbackLog;
        _options = options;
    }

    public async Task HandleAsync(ReconcileBillingWebhookCommand command, CancellationToken cancellationToken)
    {
        // Reject a forgery BEFORE decoding or touching any row — the signature is the only authentication an
        // unauthenticated webhook has. Then hand the decoded result to the shared reconcile core.
        if (!_signature.Verify(command.Data, command.Signature))
            throw new InvalidOperationException("platform.billing.invalid_signature");

        var payload = Decode(command.Data);
        await ReconcileResultAsync(payload.OrderId, payload.Status, payload.CardToken, payload.CardMask, payload.CardBrand, cancellationToken)
            .ConfigureAwait(false);
    }

    // The reconcile core, shared by the unauthenticated webhook (above, after signature-verify + decode) and
    // the stuck-charge status re-query (#3216 / 3180g). The status re-query is a TRUSTED direct API response to
    // a request WE issued, not an untrusted callback, so it reaches here already decoded and WITHOUT a
    // signature step — the (order_id, status) dedup remains the exactly-once guarantee either way, so a status
    // result and a late original callback for the same charge apply exactly one and no-op the other.
    public async Task ReconcileResultAsync(
        string orderId, string status, string? cardToken, string? cardMask, string? cardBrand, CancellationToken cancellationToken)
    {
        if (!BillingOrderReference.TryParse(orderId, out var order))
            throw new InvalidOperationException("platform.billing.order_unrecognized");

        var outcome = Classify(status);
        if (outcome == ChargeOutcome.Pending)
            return; // a non-terminal notification — nothing to apply, nothing to dedup.

        // Idempotency: a replay of the same (order_id, status) is a no-op; the unique index backs this up for
        // a replay that races past the check.
        if (await _callbackLog.IsProcessedAsync(orderId, status, cancellationToken).ConfigureAwait(false))
            return;

        var now = DateTimeOffset.UtcNow;

        var subscription = await _subscriptions.FindBySubjectAsync(order.Subject, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            // An orphaned result — no subscription for this subject (a stale/foreign order that still parsed).
            // ACKNOWLEDGE it (dedup + 200) rather than throw, which would 500 the webhook and make the provider
            // retry the doomed callback forever — the out-of-state-callback policy the transitions follow (#3210).
            await _callbackLog.RecordAsync(orderId, status, now, cancellationToken).ConfigureAwait(false);
            await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        var payload = new CallbackPayload(orderId, status, cardToken, cardMask, cardBrand);
        await ApplyAsync(order, outcome, payload, subscription, now, cancellationToken).ConfigureAwait(false);

        // Stage the dedup row and commit everything — the transition, any new payment method, and the dedup
        // row — in ONE SaveChanges (the repositories share the scoped PlatformDbContext). The unique
        // (order_id, status) index makes a concurrent replay roll the whole transaction back rather than
        // transition twice, so the reconcile is atomic and exactly-once.
        await _callbackLog.RecordAsync(orderId, status, now, cancellationToken).ConfigureAwait(false);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // Applies the transition the callback dictates, but NEVER lets an aggregate reject one: a callback that
    // arrives for a subscription that has since moved to an incompatible state (a Cancelled subject's
    // in-flight capture, a renewal for a no-longer-Active subject) is ACKNOWLEDGED — deduped and 200'd by
    // the caller — not thrown. A throw here would 500 the webhook, and because the dedup row is written
    // only after this returns, the provider would retry the same doomed callback forever. So every branch
    // is guarded by the exact precondition the aggregate enforces; an out-of-state callback is a no-op.
    private async Task ApplyAsync(
        BillingOrderReference order, ChargeOutcome outcome, CallbackPayload payload,
        Subscription subscription, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var periodEnd = now.AddMonths(subscription.Period.Months());

        switch (order.Purpose)
        {
            // The hosted capture IS the first real charge: a success saves the card and, unless the subject
            // is already Active (a card replacement), converts the trial / recovers past-due / resubscribes
            // a suspended subject to Active. A Cancelled subject cannot attach a card (AttachPaymentMethod
            // refuses it — they must resubscribe first), so an out-of-order capture on one is acknowledged
            // without transitioning rather than looping the provider's retries.
            case BillingChargePurpose.Capture when outcome == ChargeOutcome.Success
                && subscription.Status != SubscriptionStatus.Cancelled:
                var methodId = await SavePaymentMethodAsync(order.Subject, payload, now, cancellationToken).ConfigureAwait(false);
                subscription.AttachPaymentMethod(methodId, now);
                if (subscription.Status != SubscriptionStatus.Active)
                    subscription.Activate(now, periodEnd);
                break;

            // A renewal success advances the paid period; a failure enters dunning. Both accept only an
            // Active or PastDue subscription — a renewal callback for any other state is a late/out-of-order
            // event, acknowledged without transitioning.
            case BillingChargePurpose.Renewal when subscription.Status
                is SubscriptionStatus.Active or SubscriptionStatus.PastDue:
                if (outcome == ChargeOutcome.Success)
                    subscription.Renew(now, periodEnd, periodEnd);
                else
                    subscription.RecordChargeFailure(now, Dunning);
                break;

            // The scheduler's trial-convert token charge (#3212), Trialing only. Success converts the trial
            // to Active; a failure lapses it to Suspended (owner ruling A: a never-paid card earns no paid
            // grace). ExpireTrial's trial-ended precondition holds because the scheduler only fires a
            // conversion charge once TrialEndsAt<=now.
            case BillingChargePurpose.Conversion when subscription.Status == SubscriptionStatus.Trialing:
                if (outcome == ChargeOutcome.Success)
                    subscription.Activate(now, periodEnd);
                else
                    subscription.ExpireTrial(now);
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
        SubscriptionSubject subject, CallbackPayload payload, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(payload.CardToken))
            throw new InvalidOperationException("platform.billing.capture_token_missing");

        var tokenHash = _tokenHasher.Hash(payload.CardToken);
        var method = BillingPaymentMethod.Save(
            subject, BillingProvider.LiqPay, new RecurringToken(payload.CardToken), tokenHash,
            ParseCardDisplay(payload.CardMask, payload.CardBrand), now);
        await _paymentMethods.AddAsync(method, cancellationToken).ConfigureAwait(false);
        return method.Id;
    }

    private ChargeOutcome Classify(string status)
    {
        if (string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
            return ChargeOutcome.Success;
        // "sandbox" activates a REAL subscription, so it counts as success only where explicitly allowed
        // (non-prod). In production it is inert — treated as non-terminal, so it neither transitions nor
        // dedups (#3211).
        if (string.Equals(status, "sandbox", StringComparison.OrdinalIgnoreCase))
            return _options.AllowSandboxSuccess ? ChargeOutcome.Success : ChargeOutcome.Pending;
        if (FailureStatuses.Contains(status))
            return ChargeOutcome.Failure;
        return ChargeOutcome.Pending;
    }

    // The webhook's decoded fields. CardToken/CardMask/CardBrand are present only on a hosted-capture
    // (action:pay + recurringbytoken) callback — LiqPay's reusable-token fields for the saved card.
    private static CallbackPayload Decode(string data)
    {
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(data));
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        return new CallbackPayload(
            OrderId: GetString(root, "order_id"),
            Status: GetString(root, "status"),
            CardToken: GetOptional(root, "token"),
            CardMask: GetOptional(root, "sender_card_mask2"),
            CardBrand: GetOptional(root, "sender_card_type"));
    }

    private static string GetString(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    private static string? GetOptional(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) ? value.GetString() : null;

    // sender_card_mask2 is "473118*50" — six BIN digits, a "*", then only the last TWO digits (that is all
    // LiqPay discloses; the mirrored Payments callback reads the same two). So the shown tail is the
    // trailing two chars, never four — [^4..] on "473118*50" would return "8*50", a "*" and a BIN digit.
    // Expiry is never in this callback and is never guessed; brand is LiqPay's own sender_card_type, stored
    // raw (Platform keeps no card-brand lookup — that lives in the separate Payments context).
    private static CardDisplay ParseCardDisplay(string? cardMask, string? cardBrand)
    {
        var brand = string.IsNullOrWhiteSpace(cardBrand) ? "card" : cardBrand;
        var last = string.IsNullOrWhiteSpace(cardMask) || cardMask.Length < 2 ? "00" : cardMask[^2..];
        return new CardDisplay(brand, last);
    }

    private sealed record CallbackPayload(
        string OrderId, string Status, string? CardToken, string? CardMask, string? CardBrand);

    private enum ChargeOutcome { Success, Failure, Pending }
}
