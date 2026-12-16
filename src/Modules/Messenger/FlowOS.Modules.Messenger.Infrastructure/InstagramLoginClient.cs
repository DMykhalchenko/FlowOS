// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Web;
using FlowOS.Modules.Messenger.Application.Ports;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Messenger.Infrastructure;

// Meta v2 L1 (#10243) — Instagram API with Instagram Login: the code is exchanged at api.instagram.com (a form POST signed with the
// INSTAGRAM app secret), and /me is read on graph.instagram.com. developers.facebook.com/docs/instagram-platform/instagram-api-with-instagram-login.
// Refusal keys follow MetaGraphOAuthClient's: unreachable / unparseable / rejected; nothing written to a key is a token or a code.
public sealed class InstagramLoginClient : IInstagramLoginClient
{
    private readonly HttpClient _http;
    private readonly MetaAppOptions _options;

    public InstagramLoginClient(HttpClient http, IOptions<MetaAppOptions> options)
    {
        _http = http;
        _options = options.Value;
    }

    public async Task<string> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(redirectUri);

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = _options.InstagramAppId,
            ["client_secret"] = _options.InstagramAppSecret,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = redirectUri,
            ["code"] = code,
        });

        var root = await ReadAsync(() => _http.PostAsync(_options.InstagramTokenUrl, form, cancellationToken), "exchange", cancellationToken);

        // The answer has been both a flat object and {"data":[{…}]} across API versions; read either.
        var item = root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0 ? data[0] : root;
        return item.TryGetProperty("access_token", out var token) && token.GetString() is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException("messenger.instagram_exchange_rejected");
    }

    public async Task<InstagramProfile> GetProfileAsync(string accessToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["fields"] = "user_id,username,account_type";
        query["access_token"] = accessToken;

        var root = await ReadAsync(() => _http.GetAsync($"{_options.InstagramGraphBaseUrl}/me?{query}", cancellationToken), "profile", cancellationToken);

        var userId = ReadId(root, "user_id") ?? ReadId(root, "id");
        var username = root.TryGetProperty("username", out var u) ? u.GetString() : null;
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(username))
            throw new InvalidOperationException("messenger.instagram_profile_rejected");

        var accountType = root.TryGetProperty("account_type", out var t) ? t.GetString() : null;
        return new InstagramProfile(userId, username, accountType);
    }

    // Instagram returns user_id as a number in some answers and a string in others.
    private static string? ReadId(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null }
            : null;

    private static async Task<JsonElement> ReadAsync(Func<Task<HttpResponseMessage>> send, string step, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await send().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException($"messenger.instagram_{step}_unreachable", ex);
        }

        using (response)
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
                throw new InvalidOperationException($"messenger.instagram_{step}_unparseable", ex);
            }

            if (!response.IsSuccessStatusCode || root.TryGetProperty("error", out _) || root.TryGetProperty("error_type", out _))
                throw new InvalidOperationException($"messenger.instagram_{step}_rejected");

            return root;
        }
    }
}
