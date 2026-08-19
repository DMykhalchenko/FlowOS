// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Billing;

// The actual outbound POST of a signed billing request to the provider (#3180f) — the FIRST real network
// call in platform billing (3180a-e only BUILD signed requests). A port so the Application scheduler stays
// testable with a stubbed transport and no live LiqPay call reaches CI.
//
// The authoritative result of a charge NEVER comes from here — it arrives async on the webhook. This only
// reports whether the request was DELIVERED. A transport error (timeout, 5xx, network) is emphatically NOT
// a charge failure: the charge may well have landed, so the caller must leave the charge in-flight and must
// NOT start dunning; the stuck-in-flight recovery settles it later. The provider's synchronous response
// body is returned for LOGGING only — it must never drive a subscription transition (that would race the
// authoritative webhook).
public interface IBillingHttpTransport
{
    Task<BillingTransportResult> PostAsync(BillingProviderRequest request, CancellationToken cancellationToken);
}

public enum BillingTransportOutcome
{
    // The provider accepted the request (HTTP 2xx). The authoritative result still arrives on the webhook.
    Delivered,

    // Timeout, 5xx, or a network error — the outcome is UNKNOWN. Never treat as a charge failure.
    TransportError,
}

// SyncResponseBody is the provider's synchronous JSON, kept for logging/diagnostics only.
public readonly record struct BillingTransportResult(BillingTransportOutcome Outcome, string? SyncResponseBody);
