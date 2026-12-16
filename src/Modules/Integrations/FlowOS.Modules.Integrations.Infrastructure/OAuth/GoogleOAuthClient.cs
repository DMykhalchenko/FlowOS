// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Integrations.Application.OAuth;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Integrations.Infrastructure.OAuth;

// #3173 — Pattern A's code->token exchange. Typed HttpClient (AddHttpClient<GoogleOAuthClient>), same
// convention as GoogleCalendarAdapter/MetaGraphOAuthClient/Practitioner's own GoogleOAuthClient: no
// provider SDK, a fake HttpMessageHandler is how tests exercise this without a live Google call.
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

        return await PostAndParseAsync(form, "exchange", requireExternalAccountReference: true, cancellationToken).ConfigureAwait(false);
    }

    // #3173 — same token endpoint, grant_type=refresh_token. Deliberately shares PostAndParseAsync with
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

        return await PostAndParseAsync(form, "refresh", requireExternalAccountReference: false, cancellationToken).ConfigureAwait(false);
    }

    // `grant` names which error vocabulary the failure speaks — integration.google_oauth_exchange_* vs
    // *_refresh_* — so a log line distinguishes "an admin just failed to connect and is watching" from
    // "a connection made hours ago quietly stopped refreshing and nobody is".
    private async Task<GoogleOAuthTokenResult> PostAndParseAsync(
        Dictionary<string, string> form, string grant, bool requireExternalAccountReference, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException($"{DomainErrorCodes.Integration.GoogleOAuthTokenRequestFailed}_{grant}_unreachable", ex);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(body);
            root = document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"{DomainErrorCodes.Integration.GoogleOAuthTokenRequestFailed}_{grant}_unparseable", ex);
        }

        if (!response.IsSuccessStatusCode || root.TryGetProperty("error", out _))
            throw new InvalidOperationException($"{DomainErrorCodes.Integration.GoogleOAuthTokenRequestFailed}_{grant}_rejected");

        var accessToken = root.TryGetProperty("access_token", out var tokenProp) ? tokenProp.GetString() : null;
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new InvalidOperationException($"{DomainErrorCodes.Integration.GoogleOAuthTokenRequestFailed}_{grant}_rejected");

        var refreshToken = root.TryGetProperty("refresh_token", out var refreshProp) ? refreshProp.GetString() : null;
        var expiresIn = root.TryGetProperty("expires_in", out var expiresProp) && expiresProp.TryGetInt32(out var seconds)
            ? seconds
            : 0;

        // The id_token is present only when "openid" was in the granted scope (requested alongside
        // calendar.events so a connect can name WHICH Google account is behind the credential —
        // ExternalAccount.Connect requires a non-blank externalAccountReference). Google's refresh grant
        // does not reliably re-issue one, and a refresh never changes which account a credential belongs
        // to, so a missing id_token on refresh is expected and not an error.
        var externalAccountReference = root.TryGetProperty("id_token", out var idTokenProp)
            ? ExtractSubjectFromIdToken(idTokenProp.GetString())
            : null;

        if (requireExternalAccountReference && string.IsNullOrWhiteSpace(externalAccountReference))
            throw new InvalidOperationException($"{DomainErrorCodes.Integration.GoogleOAuthTokenRequestFailed}_{grant}_no_subject");

        return new GoogleOAuthTokenResult(accessToken, refreshToken, expiresIn, externalAccountReference);
    }

    // A Google ID token is a JWT; its middle (payload) segment is base64url JSON. Read directly rather
    // than a JWT library: this arrives straight from Google's own token endpoint over TLS (a
    // server-to-server response, not a client-supplied assertion), so there is nothing here for a
    // signature check to defend against — the same trust boundary MetaGraphOAuthClient.GetProfileAsync
    // already accepts a plain Graph API response across.
    private static string? ExtractSubjectFromIdToken(string? idToken)
    {
        if (string.IsNullOrWhiteSpace(idToken))
            return null;

        var segments = idToken.Split('.');
        if (segments.Length != 3)
            return null;

        try
        {
            var payload = segments[1].PadRight(segments[1].Length + (4 - segments[1].Length % 4) % 4, '=')
                .Replace('-', '+').Replace('_', '/');
            var json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(payload));
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("sub", out var subProp) ? subProp.GetString() : null;
        }
        catch (FormatException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
