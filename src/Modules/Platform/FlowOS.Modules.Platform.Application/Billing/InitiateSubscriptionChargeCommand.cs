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
        if (purpose is not { } chargePurpose || subscription.PaymentMethodId is not { } methodId)
            return ChargeInitiationOutcome.Skipped;

        var method = await _paymentMethods.FindByIdAsync(methodId, cancellationToken).ConfigureAwait(false);
        if (method is null || method.Status != BillingPaymentMethodStatus.Active)
            return ChargeInitiationOutcome.Skipped; // no chargeable card-on-file (revoked/erased)

        var now = DateTimeOffset.UtcNow;
        var orderId = BillingOrderReference.New(chargePurpose, command.Subject).ToOrderId();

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

        var context = new BillingChargeContext(
            // Priced by the SUBJECT'S OWN period (DEC-093, #4531) — not a flat options-level amount, so a
            // six-month subscription renews at the six-month price rather than the monthly one.
            Amount: SubscriptionPlanPricing.PriceFor(subscription.Period),
            Description: _options.Description,
            OrderId: orderId,
            ServerCallbackUrl: _options.ServerCallbackUrl,
            ReceiptEmail: receiptEmail);
        var request = _provider.BuildTokenChargeRequest(method.Token, context);

        var result = await _transport.PostAsync(request, cancellationToken).ConfigureAwait(false);
        return result.Outcome == BillingTransportOutcome.TransportError
            ? ChargeInitiationOutcome.TransportError // leave in-flight; the stuck-recovery sweep settles it. NO dunning.
            : ChargeInitiationOutcome.Delivered;
    }
}
