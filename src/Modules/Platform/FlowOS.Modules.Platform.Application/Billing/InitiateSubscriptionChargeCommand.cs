// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// Issues ONE recurring charge for a due subject (#3180f) — the scheduler calls this per due subscription in
// its own scope. It arms the in-flight marker and persists it BEFORE the outbound POST, so a crash after the
// charge lands still reuses the same order_id; the authoritative result arrives later on the webhook, which
// applies the Renew/Activate/RecordChargeFailure transition. This never applies a transition itself.
public sealed record InitiateSubscriptionChargeCommand(SubscriptionSubject Subject);

// What the initiation did — the scheduler (which owns the logger) reports it. TransportError is NOT a charge
// failure: the charge is left in-flight and dunning is NOT started (the outcome is unknown).
public enum ChargeInitiationOutcome
{
    Delivered,
    TransportError,
    Skipped,
    // A full (100%) discount — the acquirer was never contacted; the period advanced via
    // RecordCompedRenewal instead (#4537).
    Comped,
    // #12093 — the card on file could not be charged (revoked): the subscription ended (or the trial expired) instead of being skipped,
    // so the next sweep does not select it again.
    EndedWithoutCard,
}

public sealed class InitiateSubscriptionChargeHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly IBillingPaymentMethodRepository _paymentMethods;
    private readonly IBillingProvider _provider;
    private readonly IBillingHttpTransport _transport;
    private readonly IBillingReceiptEmailResolver _receiptEmails;
    private readonly SubscriptionChargeOptions _options;

    public InitiateSubscriptionChargeHandler(
        ISubscriptionRepository subscriptions,
        IBillingPaymentMethodRepository paymentMethods,
        IBillingProvider provider,
        IBillingHttpTransport transport,
        IBillingReceiptEmailResolver receiptEmails,
        SubscriptionChargeOptions options)
    {
        _subscriptions = subscriptions;
        _paymentMethods = paymentMethods;
        _provider = provider;
        _transport = transport;
        _receiptEmails = receiptEmails;
        _options = options;
    }

    public async Task<ChargeInitiationOutcome> HandleAsync(InitiateSubscriptionChargeCommand command, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
            return ChargeInitiationOutcome.Skipped;

        // A Trialing subject at trial end is a convert; an Active/PastDue subject is a renewal. Any other
        // state is not chargeable — the sweep snapshot went stale between query and this re-load.
        var purpose = subscription.Status switch
        {
            SubscriptionStatus.Trialing => BillingChargePurpose.Conversion,
            SubscriptionStatus.Active or SubscriptionStatus.PastDue => BillingChargePurpose.Renewal,
            _ => (BillingChargePurpose?)null,
        };
        if (purpose is not { } chargePurpose)
            return ChargeInitiationOutcome.Skipped;

        // A fully-comped subject is never charged (#4537) — checked BEFORE the payment-method requirement
        // below, because a comp is exactly the case where no card is expected to be on file. The acquirer is
        // never contacted; the period advances the same way a paid renewal's would. Scoped to the Renewal
        // purpose (Active/PastDue): RecordCompedRenewal requires that status, and a Trialing subject's first
        // comp period is granted via GrantDiscount + Activate directly (see Application-layer wiring),
        // never through this handler's Conversion path.
        if (chargePurpose == BillingChargePurpose.Renewal && subscription.Discount is { IsFullComp: true })
        {
            var compNow = DateTimeOffset.UtcNow;
            subscription.RecordCompedRenewal(compNow, compNow.AddMonths(subscription.Period.Months()));
            await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return ChargeInitiationOutcome.Comped;
        }

        if (subscription.PaymentMethodId is not { } methodId)
            return ChargeInitiationOutcome.Skipped;

        // #12093 / DEC-429 — no chargeable card (revoked, its token erased). Skipping left the row due for every later sweep and Pro on
        // forever; it ends instead, the way a trial without a card ends. A trial expires; a paid period ends with EndWithoutCard.
        var method = await _paymentMethods.FindByIdAsync(methodId, cancellationToken).ConfigureAwait(false);
        var now = DateTimeOffset.UtcNow;
        if (method is null || method.Status != BillingPaymentMethodStatus.Active)
        {
            if (chargePurpose == BillingChargePurpose.Conversion)
                subscription.ExpireTrial(now);
            else
                subscription.EndWithoutCard(now);
            await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return ChargeInitiationOutcome.EndedWithoutCard;
        }

        var orderId = BillingOrderReference.New(chargePurpose, command.Subject, subscription.Period).ToOrderId();

        // Resolved BEFORE the in-flight marker is armed and persisted: this is a DB read, and a failure here
        // must leave the subscription untouched so the next sweep tick retries cleanly. Doing it after
        // BeginCharge+SaveChanges would arm-and-persist first and only then risk throwing — stranding the
        // subscription in-flight forever, since the sweep skips an already-armed one and the stuck-charge
        // recovery queries LiqPay for an order_id LiqPay was never told about (no POST ever went out).
        var receiptEmail = await _receiptEmails.ResolveAsync(command.Subject, cancellationToken).ConfigureAwait(false);

        // Arm and PERSIST the in-flight marker BEFORE the POST — this is the crash-safety seam: a crash after
        // the charge lands finds the same order_id and never mints a second one. BeginCharge's own guards
        // (card present, chargeable state, not already in flight) backstop the sweep query.
        subscription.BeginCharge(orderId, chargePurpose, now);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The list price by the SUBJECT'S OWN period AND kind (DEC-093/#4531, #4537) — not a flat
        // options-level amount, so a six-month subscription renews at the six-month price and a Studio
        // subject pays the Studio rate rather than falling back to the Practitioner one. A partial (non-100%)
        // discount reduces it; the discounted amount, never the list price, is what the subject is bound by
        // (mirrors DEC-093/#4402's page-vs-charge rule). The 100% case never reaches this line (see above).
        var listPrice = SubscriptionPlanPricing.PriceFor(subscription.Subject.Kind, subscription.Period);
        var amount = subscription.Discount is { } discount ? discount.Apply(listPrice) : listPrice;

        var context = new BillingChargeContext(
            Amount: amount,
            Description: _options.Description,
            OrderId: orderId,
            ServerCallbackUrl: _options.ServerCallbackUrl,
            ReceiptEmail: receiptEmail);
        var request = _provider.BuildTokenChargeRequest(method.Token, context);

        var result = await _transport.PostAsync(request, cancellationToken).ConfigureAwait(false);
        if (result.Outcome == BillingTransportOutcome.TransportError)
            return ChargeInitiationOutcome.TransportError; // leave in-flight; the stuck-recovery sweep settles it. NO dunning.

        // A SECOND write onto the same in-flight marker (#5192) — the acquirer's own reference cannot be
        // known until it answers, so it cannot be part of BeginCharge's persist-before-POST step above. Null
        // on LiqPay (no such concept) and whenever the acquirer's response discloses none; either way the
        // charge stays exactly as recoverable as it was before this write existed.
        //
        // A conditional repository write, NOT subscription.RecordAcquirerReference + SaveChangesAsync on
        // this handler's own tracked instance: that instance was loaded before the POST above and is never
        // reloaded, so it cannot see the webhook for this SAME charge landing (on a different DbContext
        // scope) in the gap between the POST returning and this line. RecordAcquirerReferenceIfStillInFlight
        // Async's WHERE-guarded UPDATE makes the check and the write one atomic statement instead of two
        // racing round trips, so a webhook that already reconciled and cleared this order loses the race
        // silently rather than having a stale reference written back over it.
        if (_provider.ExtractAcquirerReference(result.SyncResponseBody) is { Length: > 0 } acquirerReference)
        {
            await _subscriptions.RecordAcquirerReferenceIfStillInFlightAsync(
                command.Subject, orderId, acquirerReference, cancellationToken).ConfigureAwait(false);
        }

        return ChargeInitiationOutcome.Delivered;
    }
}
