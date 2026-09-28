// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlowOS.Modules.Payments.Application.Queries;

namespace FlowOS.Modules.Payments.Infrastructure.Monobank;

/// <summary>
/// #6408 — <c>GET https://api.monobank.ua/api/merchant/t2p/terminal/payment/external/status</c> (t2p docs, read
/// 2026-09-27): <c>externalPaymentId</c> query parameter, merchant <c>X-Token</c> header; 200 carries the same body
/// the callback does, 404 means no such payment in the last 90 days. Every other failure answers null, never a
/// throw — the same contract as <see cref="MonobankApiClient.GetInvoiceStatusAsync"/>, for the same reason: it runs
/// from an anonymous callback and a sweep, where a throw would 500 the one and abort the other.
/// </summary>
public sealed class MonobankTerminalApiClient : IMonobankTerminalApiClient
{
    private const string StatusUrl = "https://api.monobank.ua/api/merchant/t2p/terminal/payment/external/status";
    private const string ListUrl = "https://api.monobank.ua/api/merchant/t2p/terminal/list";
    private static readonly TimeSpan StatusQueryTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ListQueryTimeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _http;
    private readonly MonobankTerminalStatusThrottle _throttle;

    public MonobankTerminalApiClient(HttpClient http, MonobankTerminalStatusThrottle throttle)
    {
        _http = http;
        _throttle = throttle;
    }

    public async Task<MonobankTerminalStatusAnswer?> GetPaymentStatusAsync(
        string externalPaymentId, string merchantToken, CancellationToken cancellationToken)
    {
        // monobank: «не частіше ніж 1 раз на 5 секунд для одного externalPaymentId». A suppressed read is
        // inconclusive, not a verdict — and it is also what bounds a flood of forged callbacks to one read
        // per payment per window on the victim studio's own token.
        if (!_throttle.TryAcquire(externalPaymentId))
            return null;

        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"{StatusUrl}?externalPaymentId={Uri.EscapeDataString(externalPaymentId)}");
        request.Headers.Add("X-Token", merchantToken);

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
        // A timeout surfaces as OperationCanceledException; genuine shutdown (the caller's token) still propagates.
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
                return MonobankTerminalStatusAnswer.NotFound;

            if (!response.IsSuccessStatusCode)
                return null;

            // The body is never logged or stored: it carries the payer's masked card number.
            var raw = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return Parse(raw);
        }
    }

    /// <summary>
    /// #6427/DEC-151 — <c>terminal/list</c> (monobank acquiring API `TerminalListResponse`, schema read
    /// 2026-09-28): 200 carries <c>{"list":[{"code","name","terminal"}]}</c>, 403 <c>FORBIDDEN</c> means the
    /// token itself is invalid — the one failure Connect/Rotate must refuse on, not retry. Every other
    /// response (400/404/405/429/500, a transport error, a timeout, an unreadable body) is Unavailable:
    /// inconclusive, so the caller lets the studio try again rather than treating the token as rejected.
    /// </summary>
    public async Task<MonobankTerminalListResult> ListTerminalsAsync(string merchantToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ListUrl);
        request.Headers.Add("X-Token", merchantToken);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(ListQueryTimeout);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, deadline.Token).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return MonobankTerminalListResult.Unavailable;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return MonobankTerminalListResult.Unavailable;
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Forbidden)
                return MonobankTerminalListResult.Rejected;

            if (!response.IsSuccessStatusCode)
                return MonobankTerminalListResult.Unavailable;

            var raw = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var terminals = ParseTerminalList(raw);
            return terminals is null ? MonobankTerminalListResult.Unavailable : MonobankTerminalListResult.Ok(terminals);
        }
    }

    internal static IReadOnlyList<MonobankTerminalListItem>? ParseTerminalList(string raw)
    {
        TerminalListResponse? body;
        try
        {
            body = JsonSerializer.Deserialize<TerminalListResponse>(raw);
        }
        catch (JsonException)
        {
            return null;
        }

        if (body is null)
            return null;

        // «якщо терміналів у клієнта немає, список може бути пустим, відсутнім або null» — all three
        // shapes are a legitimate zero, not a parse failure.
        if (body.List is null)
            return [];

        return body.List
            .Where(t => !string.IsNullOrWhiteSpace(t.Terminal))
            .Select(t => new MonobankTerminalListItem(t.Terminal!.Trim(), Blank(t.Name) ?? string.Empty))
            .ToList();
    }

    private sealed record TerminalListResponse([property: JsonPropertyName("list")] IReadOnlyList<TerminalListEntry>? List);

    private sealed record TerminalListEntry(
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("terminal")] string? Terminal);

    internal static MonobankTerminalStatusAnswer? Parse(string raw)
    {
        StatusResponse? body;
        try
        {
            body = JsonSerializer.Deserialize<StatusResponse>(raw);
        }
        catch (JsonException)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(body?.Status))
            return null;

        return new MonobankTerminalStatusAnswer(
            MonobankTerminalStatusKind.Found,
            body.Status.Trim(),
            body.Amount,
            body.Ccy,
            Blank(body.TransactionId),
            Blank(body.InternalPaymentId),
            Blank(body.ResponseCode),
            Blank(body.ErrorMessage),
            Blank(body.Terminal),
            Blank(body.Rrn));
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // `responseCode` is documented as a string but is lenient here: a number where the doc says a string must
    // not turn a real answer into an inconclusive one.
    private sealed record StatusResponse(
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("amount")] long? Amount,
        [property: JsonPropertyName("ccy")] string? Ccy,
        [property: JsonPropertyName("terminal")] string? Terminal,
        [property: JsonPropertyName("transactionId")] string? TransactionId,
        [property: JsonPropertyName("internalPaymentId")] string? InternalPaymentId,
        [property: JsonPropertyName("responseCode"), JsonConverter(typeof(LenientStringConverter))] string? ResponseCode,
        [property: JsonPropertyName("errorMessage")] string? ErrorMessage,
        // #6425 — filled only once monobank's statement is built (same as approvalCode/maskedPan, which stay
        // unparsed since nothing needs them); a refund read soon after the charge may see this null.
        [property: JsonPropertyName("rrn")] string? Rrn);

    private sealed class LenientStringConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType switch
            {
                JsonTokenType.String => reader.GetString(),
                JsonTokenType.Number => reader.TryGetInt64(out var n) ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : reader.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture),
                JsonTokenType.Null => null,
                _ => throw new JsonException(),
            };

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) => writer.WriteStringValue(value);
    }
}

/// <summary>
/// #6408 — process-wide (one web container, by design — see AGENTS.md → Production) memory of when each T2P
/// payment was last asked about, so the per-id rate limit monobank asks for holds across circuits, the callback
/// endpoint and the sweep alike. Registered as a singleton.
/// </summary>
public sealed class MonobankTerminalStatusThrottle
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastAsked = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;

    public MonobankTerminalStatusThrottle(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
    }

    private const int PruneThreshold = 4096;

    public bool TryAcquire(string externalPaymentId)
    {
        var now = _clock.GetUtcNow();

        // Entries older than the interval decide nothing, so they are dropped once the map grows — without this
        // every payment ever asked about would stay in memory for the life of the process.
        if (_lastAsked.Count > PruneThreshold)
        {
            foreach (var entry in _lastAsked)
            {
                if (now - entry.Value >= Interval)
                    _lastAsked.TryRemove(entry);
            }
        }
        while (true)
        {
            if (!_lastAsked.TryGetValue(externalPaymentId, out var last))
            {
                if (_lastAsked.TryAdd(externalPaymentId, now))
                    return true;
                continue;
            }

            if (now - last < Interval)
                return false;

            if (_lastAsked.TryUpdate(externalPaymentId, now, last))
                return true;
        }
    }
}
