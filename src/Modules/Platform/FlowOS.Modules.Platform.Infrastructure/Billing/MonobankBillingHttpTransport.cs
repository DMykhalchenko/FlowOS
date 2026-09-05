// SPDX-License-Identifier: Apache-2.0
using System.Text;
using FlowOS.Modules.Platform.Application.Billing;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The outbound server-side renewal charge on Monobank (#5162) — the counterpart of
// LiqPayBillingHttpTransport, and the same contract: this reports whether the request was DELIVERED, never
// whether the money moved. The authoritative result arrives on the webhook.
//
// The request it posts is JSON built by MonobankBillingProvider.BuildTokenChargeRequest and carried in
// BillingProviderRequest.Data; Signature is empty because Monobank authenticates a server call by the
// X-Token HEADER rather than by signing the payload. That pairing is why the two are registered together
// and never separately (ADR-0020's all-or-nothing rule).
public sealed class MonobankBillingHttpTransport : IBillingHttpTransport
{
    private const string RequestPath = "api/merchant/wallet/payment";

    private readonly HttpClient _http;
    private readonly PlatformBillingOptions _options;

    public MonobankBillingHttpTransport(HttpClient http, IOptions<PlatformBillingOptions> options)
    {
        _http = http;
        _options = options.Value;
    }

    public async Task<BillingTransportResult> PostAsync(
        BillingProviderRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, RequestPath)
            {
                Content = new StringContent(request.Data, Encoding.UTF8, "application/json"),
            };
            message.Headers.Add("X-Token", MerchantToken());

            using var response = await _http.SendAsync(message, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            // A non-2xx is an infrastructure problem, not a decline. A declined card is reported on the
            // webhook with a failure status, exactly as on LiqPay — settling it here would race the
            // authoritative result.
            return response.IsSuccessStatusCode
                ? new BillingTransportResult(BillingTransportOutcome.Delivered, body)
                : new BillingTransportResult(BillingTransportOutcome.TransportError, body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Network error, or an HttpClient timeout (TaskCanceledException while OUR token is not
            // cancelled). Outcome unknown — the charge may have landed, so never a failure. A real
            // shutdown cancellation is not caught and propagates.
            return new BillingTransportResult(BillingTransportOutcome.TransportError, null);
        }
    }

    private string MerchantToken()
        => string.IsNullOrWhiteSpace(_options.MonobankToken)
            ? throw new InvalidOperationException("platform.billing.provider_not_configured")
            : _options.MonobankToken;
}
