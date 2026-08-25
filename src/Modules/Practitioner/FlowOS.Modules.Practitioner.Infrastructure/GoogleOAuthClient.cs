// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Practitioner.Application.Ports;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Practitioner.Infrastructure;

// Adapter boundary rule (integration-guidelines.md) — the ONLY place the Google token-endpoint URL or
// response shape is known. Typed HttpClient (AddHttpClient<GoogleOAuthClient>), same convention as
// MetaGraphOAuthClient/MonobankApiClient: no provider SDK, a fake HttpMessageHandler is how tests
// exercise this without a live Google call.
public sealed class GoogleOAuthClient : IGoogleOAuthClient
{
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";

    private readonly HttpClient _http;
    private readonly GoogleOAuthOptions _options;

    public GoogleOAuthClient(HttpClient http, IOptions<GoogleOAuthOptions> options)
    {
        _http = http;
        _options = options.Value;
    }

    public async Task<GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(redirectUri);

        var form = new Dictionary<string, string>
        {
            ["client_id"] = _options.ClientId,
            ["client_secret"] = _options.ClientSecret,
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["grant_type"] = "authorization_code",
        };

        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException("practitioner.google_oauth_exchange_unreachable", ex);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        JsonElement root;
        try
        {
            root = JsonDocument.Parse(body).RootElement;
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("practitioner.google_oauth_exchange_unparseable", ex);
        }

        if (!response.IsSuccessStatusCode || root.TryGetProperty("error", out _))
            throw new InvalidOperationException("practitioner.google_oauth_exchange_rejected");

        var accessToken = root.TryGetProperty("access_token", out var tokenProp) ? tokenProp.GetString() : null;
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new InvalidOperationException("practitioner.google_oauth_exchange_rejected");

        var refreshToken = root.TryGetProperty("refresh_token", out var refreshProp) ? refreshProp.GetString() : null;
        var expiresIn = root.TryGetProperty("expires_in", out var expiresProp) && expiresProp.TryGetInt32(out var seconds)
            ? seconds
            : 0;

        return new GoogleOAuthTokenResult(accessToken, refreshToken, expiresIn);
    }
}
