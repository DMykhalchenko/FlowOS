// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Modules.Payments.Infrastructure.Monobank;

public sealed class MonobankPublicKeyCache : IMonobankPublicKeyCache
{
    private readonly HttpClient _http;
    private readonly ILogger<MonobankPublicKeyCache> _logger;

    // One entry per merchant token, because the token is what authorizes the fetch (#5051) and tokens are
    // per-tenant — correct whether or not monobank returns the same key to every merchant, which this code
    // deliberately does not assume. Keyed by a HASH of the token, never the plaintext: the value is only a
    // lookup key, and this dictionary lives for the life of the process, so keying it by the credential
    // would leave every merchant token the app has ever decrypted sitting in memory for no reason. A
    // ConcurrentDictionary rather than a lock — the cost of two callers racing is one redundant GET.
    private readonly ConcurrentDictionary<string, CachedKey> _keysByToken = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;

    // How young an entry has to be for Invalidate to leave it alone. A real key rotation recovers within
    // this window; a flood of forged callbacks costs at most one fetch inside it. See IMonobankPublicKeyCache.
    private static readonly TimeSpan RefetchCooldown = TimeSpan.FromMinutes(1);

    // ONE constructor, with the clock optional — the shape the rest of the codebase uses (ProEntitlementQuery,
    // StudioTime, CreateBookingHandler). This is a typed HttpClient, and the typed-client factory needs a
    // constructor taking HttpClient that it can pick unambiguously; a second overload made it refuse to
    // locate one at all, which ProductionServiceGraphTests caught and a filtered local run did not.
    public MonobankPublicKeyCache(
        HttpClient http, ILogger<MonobankPublicKeyCache> logger, TimeProvider? clock = null)
    {
        _http = http;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<string> GetPublicKeyAsync(string merchantToken, CancellationToken cancellationToken)
    {
        var cacheKey = CacheKey(merchantToken);
        if (_keysByToken.TryGetValue(cacheKey, out var cached))
            return cached.Pem;

        var pem = await FetchAsync(merchantToken, cancellationToken).ConfigureAwait(false);
        _keysByToken[cacheKey] = new CachedKey(pem, _clock.GetUtcNow());
        return pem;
    }

    public bool Invalidate(string merchantToken)
    {
        var cacheKey = CacheKey(merchantToken);
        if (!_keysByToken.TryGetValue(cacheKey, out var cached))
            return false;

        // Too young to have rotated — refuse, so a forged-callback loop cannot turn itself into a
        // request flood against monobank's pubkey endpoint.
        if (_clock.GetUtcNow() - cached.FetchedAt < RefetchCooldown)
            return false;

        return _keysByToken.TryRemove(cacheKey, out _);
    }

    private static string CacheKey(string merchantToken)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(merchantToken)));

    private async Task<string> FetchAsync(string merchantToken, CancellationToken cancellationToken)
    {
        // X-Token is REQUIRED on this endpoint — without it monobank answers 400 "Токен відсутній", which
        // is what this client did until #5051. It is set per request rather than as a default header
        // because the token belongs to a tenant's connection, not to the process.
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.monobank.ua/api/merchant/pubkey");
        request.Headers.Add("X-Token", merchantToken);

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            LogFetchRejection(response.StatusCode);
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankNotConfigured);
        }

        PubKeyResponse? payload;
        try
        {
            payload = await response.Content
                .ReadFromJsonAsync<PubKeyResponse>(cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            // A 200 that is not JSON — a proxy or WAF interstitial, typically. Every other failure of
            // this fetch is reported as MonobankNotConfigured; letting this one escape as a raw
            // JsonException would surface as an unclassified 500 on an anonymous endpoint.
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankNotConfigured);
        }

        if (string.IsNullOrWhiteSpace(payload?.Key))
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankNotConfigured);

        // The field is base64 OF A PEM BLOCK, not a PEM block. Decoding here rather than at the
        // verification site keeps the encoding a fact about this endpoint, where it belongs.
        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(payload.Key));
        }
        catch (FormatException)
        {
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankNotConfigured);
        }
    }

    // Every non-2xx from this endpoint threw — and printed — as monobank_not_configured, but the classes
    // the doc distinguishes call for OPPOSITE responses: 400 "Токен відсутній" / 403 "Токен невалідний"
    // (and a 401 from anything sitting in front of the API) is a credential somebody has to fix, while
    // 429 is monobank throttling us, which resolves on its own and which reacting to by rotating a
    // credential would make worse. It matters more since the #5055 refetch cooldown, whose whole purpose
    // is to keep us off that rate limit: if it ever fails to hold, 429 is the symptom, and it printed as
    // "not configured".
    //
    // Nothing branches on the status, and this deliberately does not claim what the CALLBACK then
    // answers, because that differs by path and neither path is the 200 #5056's own text assumed: on the
    // re-fetch after a failed verification MonobankSignatureService catches this and refuses the callback,
    // while on an UNCACHED first fetch it escapes VerifySignatureAsync — which wraps only its second call
    // — through ProcessMonobankCallbackHandler and the anonymous endpoint into DomainProblemDetailsMiddleware,
    // which answers 422, so monobank retries. That escape is a pre-existing defect of its own (#5092),
    // filed rather than widened into this change.
    //
    // The THROWN message stays exactly the error code, deliberately, against #5056's own suggestion of a
    // status suffix: DomainErrorLocalizer looks the code up by exact match and its IsDomainErrorCode
    // rejects any message containing a space, so a suffix would drop this out of every caller's catch
    // filter and surface an anonymous-endpoint failure as an unclassified 500.
    private void LogFetchRejection(HttpStatusCode status)
    {
        var (level, reading) = status switch
        {
            HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                (LogLevel.Error, "the stored merchant token is missing or invalid, and stays broken until somebody fixes it"),
            HttpStatusCode.TooManyRequests =>
                (LogLevel.Warning, "monobank is throttling us; this clears on its own and rotating the credential would be wrong"),
            _ => (LogLevel.Error, "an unexpected response from the pubkey endpoint"),
        };

        _logger.Log(
            level,
            "monobank pubkey fetch failed with HTTP {Status} — {Reading}. This callback cannot be verified.",
            (int)status,
            reading);
    }

    private sealed record PubKeyResponse([property: JsonPropertyName("key")] string? Key);

    private readonly record struct CachedKey(string Pem, DateTimeOffset FetchedAt);
}
