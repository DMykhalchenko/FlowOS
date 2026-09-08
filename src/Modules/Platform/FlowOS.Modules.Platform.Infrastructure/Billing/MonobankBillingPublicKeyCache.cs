// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The acquirer's OWN public key, which is what a Monobank webhook is verified against (#5162) — unlike
// LiqPay, where the shared secret is already in options and verification is a pure computation.
//
// Fetched over HTTP, held, and re-fetched only when a signature stops validating: that is the provider's
// own instruction («робити запит на отримання нового, коли верифікація підпису з поточним ключем перестане
// працювати»), and without it ONE key rotation silently kills every webhook forever — a failure that looks
// exactly like a run of forged callbacks.
//
// A minimum age gates the re-fetch. A forged callback also fails to verify, and an attacker who could
// trigger a fetch per attempt would have a free amplifier against the acquirer's API and against our own
// request path; a key that has just been fetched cannot have rotated since.
internal interface IMonobankBillingPublicKeyCache : IDisposable
{
    Task<string> GetPublicKeyAsync(CancellationToken cancellationToken);

    // True when the cached key was dropped and a re-fetch is worth making. False means it declined —
    // nothing was cached, or the entry is too young to have rotated.
    bool Invalidate();
}

internal sealed class MonobankBillingPublicKeyCache : IMonobankBillingPublicKeyCache
{
    // Long enough that a burst of forged callbacks cannot turn each one into an outbound fetch, short
    // enough that a real rotation is picked up within one operator's attention span rather than one day's.
    private static readonly TimeSpan MinimumAgeBeforeRefetch = TimeSpan.FromMinutes(1);

    // The named client this cache fetches through. A FACTORY rather than an injected HttpClient, because
    // this object is a singleton for the process's life: a typed client held that long is the handler-
    // lifetime problem HttpClientFactory exists to solve, and the fetch happens at most once per rotation.
    public const string HttpClientName = "platform-billing-monobank-pubkey";

    private readonly IHttpClientFactory _clients;
    private readonly TimeProvider _time;
    private readonly PlatformBillingOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private string? _pem;
    private DateTimeOffset _fetchedAt;

    public MonobankBillingPublicKeyCache(
        IHttpClientFactory clients, TimeProvider time, IOptions<PlatformBillingOptions> options)
    {
        _clients = clients;
        _time = time;
        _options = options.Value;
    }

    public async Task<string> GetPublicKeyAsync(CancellationToken cancellationToken)
    {
        if (_pem is { Length: > 0 } cached)
            return cached;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Re-checked inside the gate: several callbacks arriving together must produce ONE fetch, not
            // one each.
            if (_pem is { Length: > 0 } second)
                return second;

            var http = _clients.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, "api/merchant/pubkey");
            request.Headers.Add("X-Token", MerchantToken());
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException("platform.billing.public_key_unavailable");

            var body = await response.Content
                .ReadFromJsonAsync<PublicKeyResponse>(cancellationToken)
                .ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(body?.Key))
                throw new InvalidOperationException("platform.billing.public_key_unavailable");

            // The provider answers with the PEM base64-encoded a second time; decoded here so the caller
            // holds a PEM it can import and nothing downstream has to know that detail.
            _pem = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(body.Key));
            _fetchedAt = _time.GetUtcNow();
            return _pem;
        }
        finally
        {
            _gate.Release();
        }
    }

    public bool Invalidate()
    {
        if (_pem is null || _time.GetUtcNow() - _fetchedAt < MinimumAgeBeforeRefetch)
            return false;

        _pem = null;
        return true;
    }

    // The gate is held for the process's lifetime (this is a singleton); disposing it is the container's
    // job on shutdown, and declaring so is what keeps CA1001 honest rather than suppressed.
    public void Dispose() => _gate.Dispose();

    private string MerchantToken()
        => string.IsNullOrWhiteSpace(_options.MonobankToken)
            ? throw new InvalidOperationException("platform.billing.provider_not_configured")
            : _options.MonobankToken;

    private sealed record PublicKeyResponse([property: JsonPropertyName("key")] string? Key);
}
