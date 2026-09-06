// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Text.Json;
using FlowOS.Modules.Platform.Application.Billing;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The outbound server-side renewal charge on Monobank (#5162) — the counterpart of
// LiqPayBillingHttpTransport, and the same contract: this reports whether the request was DELIVERED, never
// whether the money moved. The authoritative result arrives on the webhook.
//
// The token-charge request it posts is JSON built by MonobankBillingProvider.BuildTokenChargeRequest and
// carried in BillingProviderRequest.Data; Signature is empty because Monobank authenticates a server call by
// the X-Token HEADER rather than by signing the payload. That pairing is why the two are registered together
// and never separately (ADR-0020's all-or-nothing rule).
//
// #5192 adds a SECOND request shape this transport routes: BuildStatusRequest's invoice-status query, a GET
// against a different Monobank resource entirely. LiqPay's single checkout API dispatches every action
// (pay/paytoken/status) off one payload field at one fixed endpoint, so IBillingHttpTransport was written
// assuming "POST the built request" is the whole job — Monobank's REST API is resource-per-endpoint instead,
// so a status query cannot be that same POST. Recognizing the shape from Data (an "invoiceId" JSON envelope,
// which no token-charge payload carries) keeps that distinction entirely inside Monobank's own pair of
// classes rather than adding an HTTP-shape field to BillingProviderRequest that LiqPay would have to ignore.
public sealed class MonobankBillingHttpTransport : IBillingHttpTransport
{
    private const string TokenChargePath = "api/merchant/wallet/payment";
    private const string InvoiceStatusPath = "api/merchant/invoice/status";

    private readonly HttpClient _http;
    private readonly PlatformBillingOptions _options;

    public MonobankBillingHttpTransport(HttpClient http, IOptions<PlatformBillingOptions> options)
    {
        _http = http;
        _options = options.Value;
    }

    public Task<BillingTransportResult> PostAsync(BillingProviderRequest request, CancellationToken cancellationToken)
        => TryReadInvoiceId(request.Data) is { } invoiceId
            ? QueryInvoiceStatusAsync(invoiceId, cancellationToken)
            : PostTokenChargeAsync(request, cancellationToken);

    private async Task<BillingTransportResult> PostTokenChargeAsync(
        BillingProviderRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, TokenChargePath)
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

    // A READ-ONLY re-query (#3212/#5192) — GET, never POST, because this can never move money and must never
    // be retried into a second charge the way a dropped POST legitimately can be.
    private async Task<BillingTransportResult> QueryInvoiceStatusAsync(string invoiceId, CancellationToken cancellationToken)
    {
        try
        {
            using var message = new HttpRequestMessage(
                HttpMethod.Get, $"{InvoiceStatusPath}?invoiceId={Uri.EscapeDataString(invoiceId)}");
            message.Headers.Add("X-Token", MerchantToken());

            using var response = await _http.SendAsync(message, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            return response.IsSuccessStatusCode
                ? new BillingTransportResult(BillingTransportOutcome.Delivered, body)
                : new BillingTransportResult(BillingTransportOutcome.TransportError, body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new BillingTransportResult(BillingTransportOutcome.TransportError, null);
        }
    }

    private static string? TryReadInvoiceId(string data)
    {
        try
        {
            using var doc = JsonDocument.Parse(data);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("invoiceId", out var value)
                ? value.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string MerchantToken()
        => string.IsNullOrWhiteSpace(_options.MonobankToken)
            ? throw new InvalidOperationException("platform.billing.provider_not_configured")
            : _options.MonobankToken;
}
