// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Modules.Payments.Infrastructure.Monobank;

public sealed class MonobankApiClient : IMonobankApiClient
{
    private readonly HttpClient _http;

    public MonobankApiClient(HttpClient http) => _http = http;

    public async Task<(string InvoiceId, string PageUrl)> CreateInvoiceAsync(
        long amountKopecks, string description, string orderId,
        string webHookUrl, string redirectUrl, string merchantToken,
        bool saveCard, string? walletId, CancellationToken cancellationToken)
    {
        var payload = new
        {
            amount = amountKopecks,
            ccy = 980, // UAH ISO 4217 numeric
            merchantPaymInfo = new
            {
                reference = orderId,
                destination = description,
            },
            redirectUrl,
            webHookUrl,
            validity = 3600,
            paymentType = "debit",
            saveCardData = saveCard ? new { saveCard = true, walletId } : null,
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.monobank.ua/api/merchant/invoice/create")
        {
            Content = JsonContent.Create(payload, options: new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            })
        };
        request.Headers.Add("X-Token", merchantToken);

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException($"{DomainErrorCodes.Payment.MonobankInvoiceCreateFailed}: {err}");
        }

        var result = await response.Content.ReadFromJsonAsync<InvoiceCreateResponse>(cancellationToken).ConfigureAwait(false);
        if (result?.InvoiceId is null || result.PageUrl is null)
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankInvoiceCreateFailed);

        return (result.InvoiceId, result.PageUrl);
    }

    // A monobank that is slow is the case this sweep exists to survive, so the query gets its own short
    // deadline rather than the typed client's default 100 seconds. Per-call, NOT on HttpClient.Timeout:
    // the same client mints invoices inside a user's checkout, and a deadline tight enough to keep a
    // 200-row sweep inside its 15-minute tick would start failing real checkouts.
    private static readonly TimeSpan StatusQueryTimeout = TimeSpan.FromSeconds(10);

    public async Task<MonobankInvoiceStatusResult?> GetInvoiceStatusAsync(
        string invoiceId, string merchantToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://api.monobank.ua/api/merchant/invoice/status?invoiceId={Uri.EscapeDataString(invoiceId)}");
        request.Headers.Add("X-Token", merchantToken);

        // #5053 — every failure here answers null rather than throwing, and that asymmetry with
        // CreateInvoiceAsync above is deliberate. A create runs inside a user's checkout and its failure
        // is the answer that request needs; this runs in a batch sweep over other tenants' rows, where a
        // throw would abandon every row behind the one whose token monobank happened to refuse. And an
        // inconclusive status is not a refused payment: the caller must leave the row Pending and ask
        // again, never settle it on a query that did not reach the provider.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(StatusQueryTimeout);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, deadline.Token).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return null;
        }
        // A TIMEOUT is not an HttpRequestException — neither the client's own nor the deadline above.
        // Both surface as OperationCanceledException, so catching only HttpRequestException would let
        // exactly the unreachable-provider case escape and abort the sweep, which is the one case the
        // contract above promises to survive. Genuine SHUTDOWN still propagates: it is the caller's
        // token, and a worker being stopped must stop, not log a provider error and carry on.
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                return null;

            // Text FIRST, then parsed from it — not ReadFromJsonAsync followed by ReadAsStringAsync. The
            // body doubles as the settlement evidence (the same role the callback's raw body plays), and
            // re-reading the content stream is only safe while it happens to be buffered.
            var raw = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            InvoiceStatusResponse? result;
            try
            {
                result = JsonSerializer.Deserialize<InvoiceStatusResponse>(raw);
            }
            catch (JsonException)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(result?.Status))
                return null;

            return new MonobankInvoiceStatusResult(result.Status, result.ErrCode, raw);
        }
    }

    private sealed record InvoiceCreateResponse(
        [property: JsonPropertyName("invoiceId")] string? InvoiceId,
        [property: JsonPropertyName("pageUrl")] string? PageUrl);

    // Same field names the webhook payload uses (PaymentEndpoints reads `status` and `errCode`), because
    // it is the same invoice object — which is what lets one whitelist read both (MonobankInvoiceStatus).
    private sealed record InvoiceStatusResponse(
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("errCode")] string? ErrCode);
}
