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
    private const string RevokeEndpoint = "https://oauth2.googleapis.com/revoke";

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

        return await ParseTokenResponseAsync(response, "exchange", cancellationToken).ConfigureAwait(false);
    }

    // `grant` names which error vocabulary the failure speaks — practitioner.google_oauth_exchange_* vs
    // *_refresh_*. The two grants must stay distinguishable in a log: an exchange failure means the user
    // just failed to connect and is watching, a refresh failure means a connection made hours ago has
    // quietly stopped working and nobody is.
    private static async Task<GoogleOAuthTokenResult> ParseTokenResponseAsync(
        HttpResponseMessage response, string grant, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(body);
            root = document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"practitioner.google_oauth_{grant}_unparseable", ex);
        }

        if (!response.IsSuccessStatusCode || root.TryGetProperty("error", out _))
            throw new InvalidOperationException($"practitioner.google_oauth_{grant}_rejected");

        var accessToken = root.TryGetProperty("access_token", out var tokenProp) ? tokenProp.GetString() : null;
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new InvalidOperationException($"practitioner.google_oauth_{grant}_rejected");

        var refreshToken = root.TryGetProperty("refresh_token", out var refreshProp) ? refreshProp.GetString() : null;
        var expiresIn = root.TryGetProperty("expires_in", out var expiresProp) && expiresProp.TryGetInt32(out var seconds)
            ? seconds
            : 0;

        return new GoogleOAuthTokenResult(accessToken, refreshToken, expiresIn);
    }

    // #4562 — same token endpoint, grant_type=refresh_token. Deliberately shares ParseTokenResponse with
    // the code exchange: the two grants return the same document, and letting them drift is how one of
    // them ends up silently accepting a body with no access_token.
    public async Task<GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);

        var form = new Dictionary<string, string>
        {
            ["client_id"] = _options.ClientId,
            ["client_secret"] = _options.ClientSecret,
            ["refresh_token"] = refreshToken,
            ["grant_type"] = "refresh_token",
        };

        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException("practitioner.google_oauth_refresh_unreachable", ex);
        }

        return await ParseTokenResponseAsync(response, "refresh", cancellationToken).ConfigureAwait(false);
    }

    // #4417 — Google's own contract: POST token=<token>, 200 on success. A token Google already
    // considers gone (expired, already revoked elsewhere) still answers 200 — "revoked" and "already not
    // valid" are the same outcome from the caller's side, so only a genuine transport failure is worth
    // surfacing; the caller (RevokePractitionerIntegrationHandler) decides whether that blocks anything.
    public async Task RevokeAsync(string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        HttpResponseMessage response;
        try
        {
            response = await _http
                .PostAsync(RevokeEndpoint, new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token }), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException("practitioner.google_oauth_revoke_unreachable", ex);
        }

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("practitioner.google_oauth_revoke_rejected");
    }
}
