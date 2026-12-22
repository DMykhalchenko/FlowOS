// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FlowOS.Modules.Notifications.Infrastructure.DevicePush;

// The OAuth access token FCM HTTP v1 asks for: a service-account JWT (RS256) exchanged at Google's token endpoint. Cached until shortly before it expires; one request
// at a time refreshes it. Nothing here is logged — the key, the assertion and the token are all credentials.
internal sealed class FcmAccessTokenProvider(HttpClient http, TimeProvider clock) : IDisposable
{
    internal const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    internal const string Scope = "https://www.googleapis.com/auth/firebase.messaging";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(55);
    private static readonly TimeSpan RefreshBefore = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expires;

    public async Task<string?> GetAsync(GoogleServiceAccount account, CancellationToken cancellationToken)
    {
        if (_token is { } cached && clock.GetUtcNow() < _expires - RefreshBefore)
            return cached;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_token is { } again && clock.GetUtcNow() < _expires - RefreshBefore)
                return again;

            var now = clock.GetUtcNow();
            using var request = new HttpRequestMessage(HttpMethod.Post, TokenEndpoint)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                    ["assertion"] = BuildAssertion(account, now),
                }),
            };
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
            if (!body.RootElement.TryGetProperty("access_token", out var token) || token.GetString() is not { Length: > 0 } value)
                return null;

            _token = value;
            _expires = now + Lifetime;
            return value;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    // A 401 from FCM says the cached token is no longer accepted: the next call asks for a new one.
    public void Forget() => _token = null;

    private static string BuildAssertion(GoogleServiceAccount account, DateTimeOffset now)
    {
        var header = Base64Url(Encoding.UTF8.GetBytes("""{"alg":"RS256","typ":"JWT"}"""));
        var claims = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["iss"] = account.ClientEmail!,
            ["scope"] = Scope,
            ["aud"] = TokenEndpoint,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = (now + Lifetime).ToUnixTimeSeconds(),
        }));
        var signingInput = header + "." + claims;

        using var rsa = RSA.Create();
        rsa.ImportFromPem(account.PrivateKey!);
        var signature = rsa.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return signingInput + "." + Base64Url(signature);
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
