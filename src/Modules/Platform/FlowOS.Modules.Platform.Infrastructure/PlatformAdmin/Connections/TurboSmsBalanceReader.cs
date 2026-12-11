// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.Connections;

// DEC-321 (#7585 layer 4) — the SMS row's balance and its «Перевірити зʼєднання»: TurboSMS user/balance.json with the same key and base
// address the sender uses. The key goes in the Authorization header only; a log line names the HTTP status or the provider's code, never it.
internal sealed class TurboSmsBalanceReader : ISmsBalanceReader
{
    private readonly HttpClient _http;
    private readonly TurboSmsOptions _options;
    private readonly SmsBalanceHold _hold;
    private readonly TimeProvider _clock;
    private readonly ILogger<TurboSmsBalanceReader> _logger;

    public TurboSmsBalanceReader(
        HttpClient http, IOptions<TurboSmsOptions> options, SmsBalanceHold hold, TimeProvider clock, ILogger<TurboSmsBalanceReader> logger)
    {
        _http = http;
        _options = options.Value;
        _hold = hold;
        _clock = clock;
        _logger = logger;
    }

    public async Task<ConnectionCheckResult> ReadAsync(TimeSpan maxAge, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            return ConnectionCheckResult.NotConfigured;

        if (_hold.YoungerThan(maxAge, _clock.GetUtcNow()) is { } held)
            return held;

        var reading = await CallAsync(cancellationToken).ConfigureAwait(false);
        _hold.Keep(reading, _clock.GetUtcNow());
        return reading;
    }

    private async Task<ConnectionCheckResult> CallAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "user/balance.json")
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey) },
        };

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _logger.LogWarning("TurboSMS refused the balance request: HTTP {StatusCode}.", (int)response.StatusCode);
                return new ConnectionCheckResult(ConnectionCheckOutcome.Refused);
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("TurboSMS balance request failed: HTTP {StatusCode}.", (int)response.StatusCode);
                return new ConnectionCheckResult(ConnectionCheckOutcome.Failing);
            }

            var body = await response.Content.ReadFromJsonAsync<BalanceResponse>(cancellationToken).ConfigureAwait(false);
            if (body is { ResponseCode: 0, Result.Balance: { } balance })
                return new ConnectionCheckResult(ConnectionCheckOutcome.Ok, balance);

            _logger.LogWarning("TurboSMS answered the balance request with {ResponseStatus} ({ResponseCode}).", body?.ResponseStatus, body?.ResponseCode);
            return new ConnectionCheckResult(ConnectionCheckOutcome.Failing);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _logger.LogWarning("TurboSMS balance request got no answer: {Failure}.", ex.GetType().Name);
            return new ConnectionCheckResult(ConnectionCheckOutcome.Unreachable);
        }
    }

    private sealed record BalanceResponse(
        [property: JsonPropertyName("response_code")] int ResponseCode,
        [property: JsonPropertyName("response_status")] string? ResponseStatus,
        [property: JsonPropertyName("response_result")] BalanceResult? Result);

    private sealed record BalanceResult([property: JsonPropertyName("balance")] decimal? Balance);
}
