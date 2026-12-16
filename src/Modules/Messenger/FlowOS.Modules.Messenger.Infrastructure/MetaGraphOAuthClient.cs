// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Web;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Messenger.Infrastructure;

// Adapter boundary rule (meta-social-blueprint.md): the ONLY place a Graph API URL or response shape
// is known. Callers (#3708 person-binding, #3709 page-connection) get back a plain access token and
// never see this. Injected HttpClient (typed client, AddHttpClient<MetaGraphOAuthClient>) — swapping
// its handler for a fake is how unit tests exercise this without a live Meta call.
public sealed class MetaGraphOAuthClient : IMetaOAuthClient
{
    private readonly HttpClient _http;
    private readonly MetaAppOptions _options;

    private readonly ILogger<MetaGraphOAuthClient>? _logger;

    // The logger is optional so a caller that builds the client by hand (a test) keeps working; nothing it writes is a token, a code or a secret.
    public MetaGraphOAuthClient(HttpClient http, IOptions<MetaAppOptions> options, ILogger<MetaGraphOAuthClient>? logger = null)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<MetaOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(redirectUri);

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["client_id"] = _options.AppId;
        query["client_secret"] = _options.AppSecret;
        query["redirect_uri"] = redirectUri;
        query["code"] = code;

        var requestUri = $"{_options.GraphApiBaseUrl}/oauth/access_token?{query}";

        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(requestUri, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException("messenger.meta_oauth_exchange_unreachable", ex);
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
            throw new InvalidOperationException("messenger.meta_oauth_exchange_unparseable", ex);
        }

        if (!response.IsSuccessStatusCode || root.TryGetProperty("error", out _))
            throw new InvalidOperationException("messenger.meta_oauth_exchange_rejected");

        var accessToken = root.TryGetProperty("access_token", out var tokenProp) ? tokenProp.GetString() : null;
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new InvalidOperationException("messenger.meta_oauth_exchange_rejected");

        var expiresIn = root.TryGetProperty("expires_in", out var expiresProp) && expiresProp.TryGetInt32(out var seconds)
            ? seconds
            : 0;

        return new MetaOAuthTokenResult(accessToken, expiresIn);
    }

    public async Task<MetaProfileResult> GetProfileAsync(string userAccessToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userAccessToken);

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["fields"] = "id,name,locale";
        query["access_token"] = userAccessToken;

        var requestUri = $"{_options.GraphApiBaseUrl}/me?{query}";

        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(requestUri, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException("messenger.meta_profile_unreachable", ex);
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
            throw new InvalidOperationException("messenger.meta_profile_unparseable", ex);
        }

        if (!response.IsSuccessStatusCode || root.TryGetProperty("error", out _))
            throw new InvalidOperationException("messenger.meta_profile_rejected");

        var id = root.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
        if (string.IsNullOrWhiteSpace(id))
            throw new InvalidOperationException("messenger.meta_profile_rejected");

        var name = root.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null;
        var locale = root.TryGetProperty("locale", out var localeProp) ? localeProp.GetString() : null;

        return new MetaProfileResult(id, name, locale);
    }

    public async Task<IReadOnlyList<MetaPageResult>> GetPagesAsync(string userAccessToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userAccessToken);

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["fields"] = "id,name,access_token";
        query["access_token"] = userAccessToken;

        var requestUri = $"{_options.GraphApiBaseUrl}/me/accounts?{query}";

        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(requestUri, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException("messenger.meta_pages_unreachable", ex);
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
            throw new InvalidOperationException("messenger.meta_pages_unparseable", ex);
        }

        if (!response.IsSuccessStatusCode || root.TryGetProperty("error", out _))
            throw new InvalidOperationException("messenger.meta_pages_rejected");

        if (!root.TryGetProperty("data", out var dataProp) || dataProp.ValueKind != JsonValueKind.Array)
            return [];

        var pages = new List<MetaPageResult>();
        var itemCount = 0;
        foreach (var item in dataProp.EnumerateArray())
        {
            itemCount++;
            var id = item.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
            var name = item.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null;
            var accessToken = item.TryGetProperty("access_token", out var tokenProp) ? tokenProp.GetString() : null;

            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(accessToken))
                continue;

            pages.Add(new MetaPageResult(id, name ?? id, accessToken));
        }

        if (pages.Count == 0)
            await LogEmptyPagesAsync(userAccessToken, itemCount, cancellationToken).ConfigureAwait(false);

        return pages;
    }
    public async Task<IReadOnlyList<string>?> GetGrantedPermissionsAsync(string userAccessToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userAccessToken);

        try
        {
            var query = HttpUtility.ParseQueryString(string.Empty);
            query["access_token"] = userAccessToken;
            using var response = await _http.GetAsync($"{_options.GraphApiBaseUrl}/me/permissions?{query}", cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                return null;

            return data.EnumerateArray()
                .Where(p => p.TryGetProperty("status", out var st) && st.GetString() == "granted")
                .Select(p => p.TryGetProperty("permission", out var n) ? n.GetString() : null)
                .OfType<string>()
                .ToList();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    public async Task<string?> GetInstagramUsernameAsync(string pageId, string pageAccessToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(pageAccessToken);

        try
        {
            var query = HttpUtility.ParseQueryString(string.Empty);
            query["fields"] = "instagram_business_account{username}";
            query["access_token"] = pageAccessToken;
            using var response = await _http.GetAsync($"{_options.GraphApiBaseUrl}/{Uri.EscapeDataString(pageId)}?{query}", cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("instagram_business_account", out var ig)
                && ig.TryGetProperty("username", out var u)
                && u.GetString() is { Length: > 0 } name
                    ? name
                    : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    // Meta v2 L2 (#10243) — /debug_token, asked with the app token (app id|secret), names the kind of the token it inspects. Only USER and
    // SYSTEM_USER are answers; anything else, an error or no answer is null, which the caller records as the weaker user grant.
    public async Task<MetaTokenGrant?> GetTokenGrantAsync(string accessToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);

        try
        {
            var query = HttpUtility.ParseQueryString(string.Empty);
            query["input_token"] = accessToken;
            query["access_token"] = $"{_options.AppId}|{_options.AppSecret}";
            using var response = await _http.GetAsync($"{_options.GraphApiBaseUrl}/debug_token?{query}", cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("data", out var data) || !data.TryGetProperty("type", out var type))
                return null;

            return type.GetString() switch
            {
                "SYSTEM_USER" => MetaTokenGrant.BusinessSystemUser,
                "USER" => MetaTokenGrant.User,
                _ => null,
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    // #5374 — «no manageable Page» on production, with the Page selected in Facebook's own dialog, could not be told from «Meta returned
    // nothing» or «Meta returned Pages without a token» (both end as the same empty list). This writes what tells them apart: the item count,
    // and the permissions the TOKEN actually carries (names and statuses only — never the token). Best effort: a failure here is only logged.
    private async Task LogEmptyPagesAsync(string userAccessToken, int itemCount, CancellationToken cancellationToken)
    {
        if (_logger is null)
            return;

        string granted;
        try
        {
            var query = HttpUtility.ParseQueryString(string.Empty);
            query["access_token"] = userAccessToken;
            using var response = await _http.GetAsync($"{_options.GraphApiBaseUrl}/me/permissions?{query}", cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            granted = doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
                ? string.Join(", ", data.EnumerateArray().Select(p =>
                    $"{(p.TryGetProperty("permission", out var n) ? n.GetString() : "?")}:{(p.TryGetProperty("status", out var st) ? st.GetString() : "?")}"))
                : $"no data (HTTP {(int)response.StatusCode})";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            granted = $"unreadable ({ex.GetType().Name})";
        }

        _logger.LogWarning(
            "Graph /me/accounts yielded no usable Page: {ItemCount} item(s) returned (an item without an id or an access_token is skipped). Permissions on the token: {Granted}",
            itemCount, granted);
    }
}
