// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.Extensions.Logging;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Modules.Payments.Infrastructure.Monobank;

public sealed class MonobankApiClient : IMonobankApiClient
{
    private readonly HttpClient _http;
    private readonly ILogger<MonobankApiClient> _logger;

    public MonobankApiClient(HttpClient http, ILogger<MonobankApiClient> logger)
    {
        _http = http;
        _logger = logger;
    }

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
            validity = (int)Payment.MonobankInvoiceValidity.TotalSeconds, // one value: the domain asks the same question when it decides whether a failed invoice can still be paid (#10937 B5)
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
        // #5180 (review) — WHITESPACE, not just null. `PageUrl` is declared non-nullable on
        // MonobankInvoiceResult, so every caller is entitled to treat it as a real address; an empty
        // string passed the old `is null` check and travelled as one. It reaches an `href` (the admin
        // checkout's monobank handoff, CheckoutPage.razor), where an empty value is not an error but a
        // link back to the current page — a dead button that reports nothing. Same for InvoiceId, which
        // is what the status sweep re-queries by.
        if (string.IsNullOrWhiteSpace(result?.InvoiceId) || string.IsNullOrWhiteSpace(result.PageUrl))
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankInvoiceCreateFailed);

        return (result.InvoiceId, result.PageUrl);
    }

    // A monobank that is slow is the case this sweep exists to survive, so the query gets its own short
    // deadline rather than the typed client's default 100 seconds. Per-call, NOT on HttpClient.Timeout:
    // the same client mints invoices inside a user's checkout, and a deadline tight enough to keep a
    // 200-row sweep inside its 15-minute tick would start failing real checkouts.
    private static readonly TimeSpan StatusQueryTimeout = TimeSpan.FromSeconds(10);

    // #11064 — a receipt is a few pages; anything far larger is not one, and it is not buffered into the response.
    private const int MaxReceiptBytes = 5 * 1024 * 1024;

    public async Task<byte[]?> GetReceiptAsync(string invoiceId, string merchantToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://api.monobank.ua/api/merchant/invoice/receipt?invoiceId={Uri.EscapeDataString(invoiceId)}");
        request.Headers.Add("X-Token", merchantToken);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(StatusQueryTimeout);
        try
        {
            using var response = await _http.SendAsync(request, deadline.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Monobank receipt for {InvoiceId} is not available: HTTP {Status}.", invoiceId, (int)response.StatusCode);
                return null;
            }

            var body = await response.Content.ReadFromJsonAsync<ReceiptBody>(deadline.Token).ConfigureAwait(false);
            return DecodePdf(body?.File);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _logger.LogWarning(ex, "Monobank receipt for {InvoiceId} is not available: {ExceptionType}.", invoiceId, ex.GetType().Name);
            return null;
        }
    }

    // The file is served under our own origin, so it must be what it says: base64 of a PDF.
    private static byte[]? DecodePdf(string? file)
    {
        if (string.IsNullOrEmpty(file) || file.Length > MaxReceiptBytes / 3 * 4)
            return null;

        var bytes = new byte[file.Length];
        return Convert.TryFromBase64String(file, bytes, out var written) && bytes.AsSpan(0, written).StartsWith("%PDF"u8)
            ? bytes[..written]
            : null;
    }

    private sealed record ReceiptBody(string? File);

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
        catch (HttpRequestException ex)
        {
            // #10905 — «inconclusive» was silent, so a revoked token, a throttle and a network fault could not be told apart afterwards.
            _logger.LogWarning(ex, "Monobank invoice status for {InvoiceId} is inconclusive: transport error {ExceptionType}.", invoiceId, ex.GetType().Name);
            return null;
        }
        // A TIMEOUT is not an HttpRequestException — neither the client's own nor the deadline above.
        // Both surface as OperationCanceledException, so catching only HttpRequestException would let
        // exactly the unreachable-provider case escape and abort the sweep, which is the one case the
        // contract above promises to survive. Genuine SHUTDOWN still propagates: it is the caller's
        // token, and a worker being stopped must stop, not log a provider error and carry on.
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Monobank invoice status for {InvoiceId} is inconclusive: timed out after {Timeout}.", invoiceId, StatusQueryTimeout);
            return null;
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                // 403 is a refused token, 404 an unknown invoice, 429 a throttle: three different next steps, one `null` to the caller.
                _logger.LogWarning(
                    "Monobank invoice status for {InvoiceId} is inconclusive: HTTP {HttpStatus}.", invoiceId, (int)response.StatusCode);
                return null;
            }

            // Text FIRST, then parsed from it — not ReadFromJsonAsync followed by ReadAsStringAsync. The
            // body doubles as the settlement evidence (the same role the callback's raw body plays), and
            // re-reading the content stream is only safe while it happens to be buffered.
            var raw = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            InvoiceStatusResponse? result;
            try
            {
                result = JsonSerializer.Deserialize<InvoiceStatusResponse>(raw);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Monobank invoice status for {InvoiceId} is inconclusive: the body is not the expected JSON ({Length} chars).", invoiceId, raw.Length);
                return null;
            }

            if (string.IsNullOrWhiteSpace(result?.Status))
            {
                _logger.LogWarning("Monobank invoice status for {InvoiceId} is inconclusive: the answer carries no status.", invoiceId);
                return null;
            }

            return new MonobankInvoiceStatusResult(result.Status, result.ErrCode, raw,
                result.CancelList?.Select(c => new MonobankCancelEntry(c.Status, c.ExtRef)).ToList());
        }
    }

    // #5057 — a refund. The only call in this client that MOVES MONEY, which is why its failure handling
    // is the status query's and not the create's: a cancel whose response never arrived may still have
    // executed, so an inconclusive answer must reach the caller as "unresolved" rather than as an
    // exception the refund handler would have to guess the meaning of. Same short deadline for the same
    // reason — it is called from a batch sweep as well as from a host action.
    public async Task<MonobankCancelResult?> CancelInvoiceAsync(
        string invoiceId, string extRef, long amountKopecks, string merchantToken, CancellationToken cancellationToken)
    {
        // `items` is deliberately absent. The Acquiring doc marks it required only «у випадку активованої
        // опції фіскалізації», and CreateInvoiceAsync sends no basketOrder either — so a merchant with
        // ПРРО on would need BOTH halves, and shipping half of it here would produce a cancel that fails
        // at monobank for a reason the ledger cannot see. Whether our merchant has fiscalization enabled
        // is not something this code can measure; #5057 records it as its own question.
        var payload = new { invoiceId, extRef, amount = amountKopecks };

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.monobank.ua/api/merchant/invoice/cancel")
        {
            Content = JsonContent.Create(payload, options: new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            })
        };
        request.Headers.Add("X-Token", merchantToken);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(StatusQueryTimeout);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, deadline.Token).ConfigureAwait(false);
        }
        // LOGGED, unlike the status query above, and the asymmetry is the point: an unresolved STATUS is
        // answered by asking again a tick later, while an unresolved CANCEL is a client's refund that has
        // not happened. Every branch below returns the same `null`, so without a line here a rail that
        // never works is indistinguishable from a provider that is merely slow — the row goes Pending,
        // the sweep stays quiet (its only warning is the no-provider branch, which this rail no longer
        // takes), and PaymentExpiryWorker reaps it 24h later with nothing written down anywhere. That is
        // strictly less visible than the payment.refund_provider_unsupported this rail used to answer.
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex,
                "Monobank cancel for invoice {InvoiceId} (extRef {ExtRef}) did not reach the provider — unresolved.",
                invoiceId, extRef);
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Monobank cancel for invoice {InvoiceId} (extRef {ExtRef}) timed out after {Timeout} — unresolved.",
                invoiceId, extRef, StatusQueryTimeout);
            return null;
        }

        using (response)
        {
            // A 4xx here is NOT a refusal of the refund in the sense the ledger means. 400/404 say the
            // request was malformed or the invoice is unknown to this token, 403 says the token is wrong,
            // 429 says try later — none of them says "this money stays with the merchant", and the one
            // that could (a rejected cancellation) arrives as a 200 carrying a status word. So every
            // non-success answer is unresolved, and the status re-query decides.
            if (!response.IsSuccessStatusCode)
            {
                // The body is what names the cause — a ПРРО merchant gets a 400 about missing `items`,
                // which is a permanent configuration fault dressed as a transient one, and nothing else
                // downstream can tell those apart.
                var error = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                _logger.LogWarning(
                    "Monobank cancel for invoice {InvoiceId} (extRef {ExtRef}) answered {StatusCode}: {Body} — unresolved.",
                    invoiceId, extRef, (int)response.StatusCode, error);

                // #11291 — errCode 1001 «insufficient funds» is monobank saying the acquiring balance cannot cover the
                // refund: nothing moved, so it is a definite refusal, not an unresolved call (measured on prod: two
                // attempts held the order's refund slot for 24 h, then read as a LiqPay failure).
                if (response.StatusCode == System.Net.HttpStatusCode.BadRequest && ReadErrorCode(error) == InsufficientFundsErrorCode)
                    return new MonobankCancelResult("failure", error, InsufficientFundsErrorCode);

                return null;
            }

            var raw = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            CancelResponse? result;
            try
            {
                result = JsonSerializer.Deserialize<CancelResponse>(raw);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex,
                    "Monobank cancel for invoice {InvoiceId} (extRef {ExtRef}) returned an unparseable body — unresolved.",
                    invoiceId, extRef);
                return null;
            }

            if (string.IsNullOrWhiteSpace(result?.Status))
            {
                _logger.LogWarning(
                    "Monobank cancel for invoice {InvoiceId} (extRef {ExtRef}) returned no status — unresolved.",
                    invoiceId, extRef);
                return null;
            }

            return new MonobankCancelResult(result.Status, raw);
        }
    }

    private sealed record InvoiceCreateResponse(
        [property: JsonPropertyName("invoiceId")] string? InvoiceId,
        [property: JsonPropertyName("pageUrl")] string? PageUrl);

    // Same field names the webhook payload uses (PaymentEndpoints reads `status` and `errCode`), because
    // it is the same invoice object — which is what lets one whitelist read both (MonobankInvoiceStatus).
    private sealed record InvoiceStatusResponse(
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("errCode")] string? ErrCode,
        [property: JsonPropertyName("cancelList")] IReadOnlyList<CancelEntryResponse>? CancelList = null);

    // Its OWN wire type rather than deserializing straight into MonobankCancelEntry, and the reason is a
    // silent one: this client parses with default JsonSerializerOptions, which match property names
    // CASE-SENSITIVELY. A port record named Status/ExtRef would bind nothing at all against monobank's
    // `status`/`extRef` and hand every caller an entry of nulls — which reads exactly like "monobank has
    // not listed this cancellation yet", the one answer that makes the sweep wait forever instead of
    // resolving. Every other field on the wire here carries an explicit name for the same reason.
    private sealed record CancelEntryResponse(
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("extRef")] string? ExtRef);

    // { "status": "processing", "createdDate": ..., "modifiedDate": ... } — the two dates are monobank's
    // own bookkeeping and name nothing we correlate on, so only the status is read.
    private const string InsufficientFundsErrorCode = "1001";

    private static string? ReadErrorCode(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<ErrorResponse>(body)?.ErrCode;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record ErrorResponse([property: JsonPropertyName("errCode")] string? ErrCode);

    private sealed record CancelResponse(
        [property: JsonPropertyName("status")] string? Status);
}
