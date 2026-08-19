// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// Settles ONE in-flight charge whose webhook result never arrived (#3216 / 3180g). A charge left in-flight
// (ChargeInitiatedAt set) is never re-swept for charging, so a genuinely lost callback would silently stop a
// subject from renewing. This re-queries the provider for the order's authoritative result — a READ-ONLY
// status call that can NEVER charge — and feeds it through the SAME reconcile core the webhook uses, so the
// transition (Renew / Activate / RecordChargeFailure) lands and clears the marker. Exactly-once holds because
// the status result and any late original callback share the (order_id, status) dedup key.
public sealed record ResolveStuckChargeCommand(SubscriptionSubject Subject);

public sealed class ResolveStuckChargeHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly IBillingProvider _provider;
    private readonly IBillingHttpTransport _transport;
    private readonly ReconcileBillingWebhookHandler _reconcile;

    public ResolveStuckChargeHandler(
        ISubscriptionRepository subscriptions,
        IBillingProvider provider,
        IBillingHttpTransport transport,
        ReconcileBillingWebhookHandler reconcile)
    {
        _subscriptions = subscriptions;
        _provider = provider;
        _transport = transport;
        _reconcile = reconcile;
    }

    public async Task HandleAsync(ResolveStuckChargeCommand command, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false);
        if (subscription?.PendingChargeOrderId is not { } orderId)
            return; // already resolved between the snapshot and now — the marker is gone.

        var request = _provider.BuildStatusRequest(orderId);
        var result = await _transport.PostAsync(request, cancellationToken).ConfigureAwait(false);

        // A transport error (or an empty body) on the STATUS query is itself inconclusive — leave the charge
        // in-flight so the next sweep re-queries. A status query can never charge, so retrying it is safe.
        if (result.Outcome != BillingTransportOutcome.Delivered || string.IsNullOrWhiteSpace(result.SyncResponseBody))
            return;

        if (ParseStatus(result.SyncResponseBody) is not { } status)
            return; // unrecognized response shape — leave in-flight for the next sweep.

        // A stuck charge is a renewal/conversion TOKEN charge — the card is already on file, so the status
        // response carries no new token to save; the transition is driven by the status alone.
        await _reconcile.ReconcileResultAsync(orderId, status, cardToken: null, cardMask: null, cardBrand: null, cancellationToken)
            .ConfigureAwait(false);
    }

    // The LiqPay server-API status response is a plain JSON object carrying the same "status" vocabulary the
    // webhook classifies. Malformed JSON is treated as "unknown" (leave in-flight), never as a failure.
    private static string? ParseStatus(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("status", out var status) ? status.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
