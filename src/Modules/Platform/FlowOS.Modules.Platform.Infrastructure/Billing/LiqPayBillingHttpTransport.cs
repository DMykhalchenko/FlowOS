// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Billing;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The real outbound POST of a signed billing request to LiqPay's server API (#3180f) — the FIRST live
// network call in platform billing. Posts the form fields (data, signature) LiqPay expects; the base address
// is configured (PlatformBillingOptions.ApiBaseUrl) on the typed HttpClient. The synchronous JSON response is
// returned for LOGGING only — the authoritative result arrives on the webhook. Any timeout / 5xx / network
// error is reported as TransportError (outcome unknown), NEVER as a charge failure.
public sealed class LiqPayBillingHttpTransport : IBillingHttpTransport
{
    public const string HttpClientName = "platform-billing-liqpay";
    private const string RequestPath = "api/request";

    private readonly HttpClient _http;

    public LiqPayBillingHttpTransport(HttpClient http) => _http = http;

    public async Task<BillingTransportResult> PostAsync(BillingProviderRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["data"] = request.Data,
                ["signature"] = request.Signature,
            });

            using var response = await _http.PostAsync(RequestPath, content, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            // A non-2xx is an infrastructure problem, not a decline — LiqPay signals a decline with HTTP 200
            // and a "failure" status IN the body, which is reconciled via the webhook, not here.
            return response.IsSuccessStatusCode
                ? new BillingTransportResult(BillingTransportOutcome.Delivered, body)
                : new BillingTransportResult(BillingTransportOutcome.TransportError, body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Network error, or an HttpClient timeout (TaskCanceledException while OUR token is not cancelled).
            // Outcome unknown — the charge may have landed, so this is a transport error, never a failure.
            // A real shutdown cancellation (token cancelled) is not caught and propagates.
            return new BillingTransportResult(BillingTransportOutcome.TransportError, null);
        }
    }
}
