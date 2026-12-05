// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Telegram.Bot;
using Telegram.Bot.Exceptions;

namespace FlowOS.Web.Telegram;

/// #12209 spike, STAGING ONLY: one real «Log In With Telegram» round trip (OpenID Connect, Authorization Code + PKCE) that signs NOBODY in.
/// It answers three questions on a real phone: does the flow come back to the browser by itself (the flow cookie survives or not), is the
/// token's `id` the Telegram user id our `tg-` keys hold, and does `telegram:bot_access` let the platform bot write first. It is mapped
/// only when the environment is Staging and the client id is set, and the build layer of #12209 deletes this file.
internal static class TelegramOidcSpikeEndpoints
{
    internal const string StartPath = "/spike/telegram-oidc";
    internal const string MessagePath = "/spike/telegram-oidc/message";

    // The callback registered in @BotFather for staging and prod; the build layer's OIDC handler takes it over.
    internal const string CallbackPath = "/signin-telegram";

    private const string Issuer = "https://oauth.telegram.org";
    private const string FlowCookie = "flowos-tg-oidc-spike";
    private const string IdCookie = "flowos-tg-oidc-spike-id";
    private const string ProtectorPurpose = "FlowOS.Telegram.OidcSpike.v1";
    private const string ClientIdKey = "Auth:Social:Telegram:ClientId";
    private const string ClientSecretKey = "Auth:Social:Telegram:ClientSecret";
    private static readonly TimeSpan FlowLifetime = TimeSpan.FromMinutes(15);

    private static readonly ConfigurationManager<OpenIdConnectConfiguration> Discovery = new(
        Issuer + "/.well-known/openid-configuration",
        new OpenIdConnectConfigurationRetriever(),
        // Telegram answers a non-browser client with `content-encoding: gzip` whether it asked or not (measured 2026-12-05 with a `dotnet`
        // user agent), and the retriever's default HttpClient does not decompress: the first live run read gzip bytes as JSON (IDX10805).
        new HttpDocumentRetriever(new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All, CheckCertificateRevocationList = true })) { RequireHttps = true });

    internal static void MapTelegramOidcSpike(this WebApplication app)
    {
        if (!app.Environment.IsStaging() || string.IsNullOrWhiteSpace(app.Configuration[ClientIdKey]))
            return;

        app.MapGet(StartPath, Start).AllowAnonymous();
        app.MapGet(CallbackPath, CallbackAsync).AllowAnonymous();
        app.MapPost(MessagePath, SendTestMessageAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static IResult Start(HttpContext ctx, IConfiguration config, IDataProtectionProvider dp, TimeProvider clock)
    {
        var state = RandomToken();
        var verifier = RandomToken();
        var nonce = RandomToken();
        var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var issuedAt = clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

        ctx.Response.Cookies.Append(
            FlowCookie,
            Protector(dp).Protect(string.Join('|', state, verifier, nonce, issuedAt)),
            SpikeCookie(FlowLifetime));

        var query = new Dictionary<string, string>
        {
            ["client_id"] = config[ClientIdKey]!,
            ["redirect_uri"] = CallbackUri(ctx),
            ["response_type"] = "code",
            ["scope"] = "openid profile telegram:bot_access",
            ["state"] = state,
            ["nonce"] = nonce,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
        };
        var url = Issuer + "/auth?" + string.Join('&', query.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}"));
        return Results.Redirect(url);
    }

    private static async Task<IResult> CallbackAsync(
        HttpContext ctx,
        IConfiguration config,
        IDataProtectionProvider dp,
        IHttpClientFactory http,
        ITelegramKeyAccounts keyAccounts,
        IPlatformTelegramBindingRepository bindings,
        TimeProvider clock,
        CancellationToken ct)
    {
        var rows = new List<(string Name, string Value)>
        {
            ("User-Agent", ctx.Request.Headers.UserAgent.ToString()),
        };

        if (ctx.Request.Query["error"].ToString() is { Length: > 0 } error)
            return Page("Telegram returned an error", rows.Append(("error", error)).Append(("error_description", ctx.Request.Query["error_description"].ToString())));

        var code = ctx.Request.Query["code"].ToString();
        var state = ctx.Request.Query["state"].ToString();
        if (code.Length == 0)
            return Page("No code in the callback", rows);

        if (!TryReadFlow(ctx, dp, clock, out var flow, out var why))
        {
            // The finding the spike exists for: the code came back, but to a browser that did not start the flow.
            rows.Add(("flow cookie", why));
            return Page("Came back WITHOUT the flow cookie — a different browser or tab finished the sign-in", rows);
        }

        rows.Add(("flow cookie", "present: the same browser that started came back"));
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(state), Encoding.ASCII.GetBytes(flow.State)))
            return Page("state does not match — refused", rows);

        var clientId = config[ClientIdKey]!;
        var secret = config[ClientSecretKey];
        if (string.IsNullOrWhiteSpace(secret))
            return Page($"{ClientSecretKey} is not set on this stand", rows);

        using var request = new HttpRequestMessage(HttpMethod.Post, Issuer + "/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = CallbackUri(ctx),
                ["client_id"] = clientId,
                ["code_verifier"] = flow.Verifier,
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Uri.EscapeDataString(clientId)}:{Uri.EscapeDataString(secret)}")));

        using var response = await http.CreateClient(nameof(TelegramOidcSpikeEndpoints)).SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            return Page($"Token exchange failed: HTTP {(int)response.StatusCode}", rows.Append(("token endpoint said", ErrorOf(body))));

        using var json = JsonDocument.Parse(body);
        if (!json.RootElement.TryGetProperty("id_token", out var idTokenElement) || idTokenElement.GetString() is not { } idToken)
            return Page("Token response has no id_token", rows);

        var discovery = await Discovery.GetConfigurationAsync(ct);
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuer = Issuer,
            ValidAudience = clientId,
            IssuerSigningKeys = discovery.SigningKeys,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
        });
        if (!validation.IsValid)
            return Page("ID token REJECTED", rows.Append(("reason", validation.Exception?.Message ?? "unknown")));

        rows.Add(("signature, iss, aud, exp", "valid (JWKS of " + Issuer + ")"));
        var token = (JsonWebToken)validation.SecurityToken;
        // A nonce that came back different is refused like a `state` mismatch; one Telegram does not return at all is only reported —
        // whether it does is one of the things the spike measures.
        var nonceReturned = token.TryGetPayloadValue<string>("nonce", out var nonce);
        if (nonceReturned && nonce != flow.Nonce)
            return Page("nonce does not match — refused", rows);

        rows.Add(("nonce", nonceReturned ? "returned and matches" : "not returned by Telegram"));
        foreach (var claim in token.Claims)
            rows.Add(("claim " + claim.Type, claim.Value));

        if (!token.TryGetPayloadValue<long>("id", out var telegramUserId))
            return Page("Valid token, but no numeric `id` claim", rows);

        var account = await keyAccounts.AccountKeyedByAsync(telegramUserId, ct);
        rows.Add(($"account keyed tg-{telegramUserId}", account is { } a ? $"EXISTS ({a})" : "none on this stand"));
        var binding = await bindings.FindActiveByTelegramUserIdAsync(telegramUserId, ct);
        rows.Add(("active platform-bot binding for this id", binding is null ? "none" : $"yes, chat {binding.TelegramChatId}"));

        ctx.Response.Cookies.Append(
            IdCookie,
            Protector(dp).Protect(telegramUserId.ToString(CultureInfo.InvariantCulture)),
            SpikeCookie(FlowLifetime));
        ctx.Response.Cookies.Delete(FlowCookie);

        return Page("Signed token received — nobody was signed in", rows, offerMessage: true);
    }

    private static async Task<IResult> SendTestMessageAsync(
        HttpContext ctx,
        IDataProtectionProvider dp,
        IOptions<PlatformTelegramBotOptions> bot,
        CancellationToken ct)
    {
        if (!ctx.Request.Cookies.TryGetValue(IdCookie, out var protectedId)
            || !TryUnprotect(dp, protectedId, out var raw)
            || !long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var telegramUserId))
            return Page("No verified Telegram id in this browser — run the sign-in first", []);

        if (string.IsNullOrWhiteSpace(bot.Value.BotToken))
            return Page("The platform bot has no token on this stand", []);

        // TelegramBotClient, as PlatformTelegramBotSender uses, and never a factory HttpClient: the token is in the request PATH, and a factory
        // client's logging handler writes the URI at Information (review of #12211). Not the sender itself: it answers true/false, and the spike
        // needs Telegram's own words, which ApiRequestException carries.
        var chatId = telegramUserId.ToString(CultureInfo.InvariantCulture);
        try
        {
            await new TelegramBotClient(bot.Value.BotToken).SendMessage(
                telegramUserId, "FlowOS: тестове повідомлення (#12209). Відповідати не треба.", cancellationToken: ct);
            return Page("The bot's message was ACCEPTED by Telegram — check the chat", [("chat_id", chatId)]);
        }
        catch (ApiRequestException e)
        {
            return Page("The bot's message was REFUSED", [("chat_id", chatId), ("error_code", e.ErrorCode.ToString(CultureInfo.InvariantCulture)), ("Telegram said", e.Message)]);
        }
    }

    private static bool TryReadFlow(HttpContext ctx, IDataProtectionProvider dp, TimeProvider clock, out (string State, string Verifier, string Nonce) flow, out string why)
    {
        flow = default;
        if (!ctx.Request.Cookies.TryGetValue(FlowCookie, out var cookie))
        {
            why = "absent";
            return false;
        }

        if (!TryUnprotect(dp, cookie, out var raw) || raw.Split('|') is not [var state, var verifier, var nonce, var issuedAt]
            || !long.TryParse(issuedAt, NumberStyles.None, CultureInfo.InvariantCulture, out var issued))
        {
            why = "unreadable";
            return false;
        }

        if (clock.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(issued) > FlowLifetime)
        {
            why = "expired";
            return false;
        }

        flow = (state, verifier, nonce);
        why = string.Empty;
        return true;
    }

    private static bool TryUnprotect(IDataProtectionProvider dp, string value, out string raw)
    {
        try
        {
            raw = Protector(dp).Unprotect(value);
            return true;
        }
        catch (CryptographicException)
        {
            raw = string.Empty;
            return false;
        }
    }

    // Only `ok`, `error_code` and `description` (or OAuth's `error` / `error_description`) — never echo a body that could carry a token.
    private static string ErrorOf(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var parts = new[] { "ok", "error_code", "description", "error", "error_description" }
                .Where(k => json.RootElement.TryGetProperty(k, out _))
                .Select(k => $"{k}={json.RootElement.GetProperty(k)}");
            return string.Join("; ", parts);
        }
        catch (JsonException)
        {
            return "(not JSON)";
        }
    }

    private static IDataProtector Protector(IDataProtectionProvider dp) => dp.CreateProtector(ProtectorPurpose);

    private static string CallbackUri(HttpContext ctx) => $"{ctx.Request.Scheme}://{ctx.Request.Host}{CallbackPath}";

    private static string RandomToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    // Lax, not Strict: the callback is a top-level GET from oauth.telegram.org, and Strict would hide the cookie from it on every browser.
    private static CookieOptions SpikeCookie(TimeSpan lifetime) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        MaxAge = lifetime,
        IsEssential = true,
    };

    private static IResult Page(string verdict, IEnumerable<(string Name, string Value)> rows, bool offerMessage = false)
    {
        var html = new StringBuilder()
            .Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
            .Append("<title>Telegram OIDC spike</title></head><body><h1>Telegram OIDC spike (#12209)</h1><p><b>")
            .Append(WebUtility.HtmlEncode(verdict))
            .Append("</b></p><table border=\"1\" cellpadding=\"4\">");
        foreach (var (name, value) in rows)
            html.Append("<tr><th align=\"left\">").Append(WebUtility.HtmlEncode(name)).Append("</th><td>").Append(WebUtility.HtmlEncode(value)).Append("</td></tr>");
        html.Append("</table>");
        if (offerMessage)
            html.Append("<form method=\"post\" action=\"").Append(MessagePath).Append("\"><p><button type=\"submit\">Send a test message from the bot</button></p></form>");
        html.Append("<p><a href=\"").Append(StartPath).Append("\">Start again</a></p></body></html>");
        return Results.Content(html.ToString(), "text/html; charset=utf-8");
    }
}
