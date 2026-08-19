// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Web;
using FlowOS.Modules.Messenger.Application.Ports;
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

    public MetaGraphOAuthClient(HttpClient http, IOptions<MetaAppOptions> options)
    {
        _http = http;
        _options = options.Value;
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
            root = JsonDocument.Parse(body).RootElement;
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
            root = JsonDocument.Parse(body).RootElement;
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
            root = JsonDocument.Parse(body).RootElement;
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
        foreach (var item in dataProp.EnumerateArray())
        {
            var id = item.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
            var name = item.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null;
            var accessToken = item.TryGetProperty("access_token", out var tokenProp) ? tokenProp.GetString() : null;

            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(accessToken))
                continue;

            pages.Add(new MetaPageResult(id, name ?? id, accessToken));
        }

        return pages;
    }
}
