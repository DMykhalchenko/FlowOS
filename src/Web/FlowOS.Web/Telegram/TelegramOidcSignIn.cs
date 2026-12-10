// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace FlowOS.Web.Telegram;

/// <summary>#12209 — «Log In With Telegram»: OpenID Connect, Authorization Code + PKCE, against oauth.telegram.org (https://core.telegram.org/bots/telegram-login).
/// The person never types a code. `/account/telegram-signin/start` hands the browser to <see cref="Begin"/>; Telegram returns it to <see cref="CallbackPath"/>.</summary>
/// <remarks>
/// The spike (#12211, #12213) measured what this relies on: the browser that started the flow is the one that comes back (the flow cookie is there); the token's `id` — not `sub` — is the
/// Telegram user id our `tg-` keys hold; the ID token lives 30 seconds, so it is validated at once; the JWKS arrives gzip-compressed and the backchannel decompresses it.
/// Scopes are `openid profile telegram:bot_access`, never `phone` (D52-X63i).
/// </remarks>
public sealed class TelegramOidcSignIn
{
    internal const string CallbackPath = "/signin-telegram";
    internal const string ClientIdKey = "Auth:Social:Telegram:ClientId";
    internal const string ClientSecretKey = "Auth:Social:Telegram:ClientSecret";
    internal const string Issuer = "https://oauth.telegram.org";
    internal const string BotAccessScope = "telegram:bot_access";

    private const string FlowCookie = "flowos-tg-oidc";
    private const string ProtectorPurpose = "FlowOS.Telegram.Oidc.v1";
    private static readonly TimeSpan FlowLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    // Telegram answers a non-browser client with `content-encoding: gzip` whether it asked or not, and the retriever's default HttpClient does not decompress it (IDX10805, measured in the spike).
    private static readonly HttpClient BackChannel = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All, CheckCertificateRevocationList = true });

    private static readonly ConfigurationManager<OpenIdConnectConfiguration> Discovery = new(
        Issuer + "/.well-known/openid-configuration",
        new OpenIdConnectConfigurationRetriever(),
        new HttpDocumentRetriever(BackChannel) { RequireHttps = true });

    private readonly IConfiguration _config;
    private readonly IDataProtectionProvider _dataProtection;
    private readonly TimeProvider _clock;

    public TelegramOidcSignIn(IConfiguration config, IDataProtectionProvider dataProtection, TimeProvider clock)
    {
        _config = config;
        _dataProtection = dataProtection;
        _clock = clock;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_config[ClientIdKey]) && !string.IsNullOrWhiteSpace(_config[ClientSecretKey]);

    internal IResult Begin(HttpContext ctx)
    {
        var state = RandomToken();
        var verifier = RandomToken();
        var nonce = RandomToken();
        var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var issuedAt = _clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

        // Lax, not Strict: the callback is a top-level GET from oauth.telegram.org, and Strict would hide the cookie from it on every browser.
        ctx.Response.Cookies.Append(
            FlowCookie,
            Protector().Protect(string.Join('|', state, verifier, nonce, issuedAt)),
            new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = "/", MaxAge = FlowLifetime, IsEssential = true });

        var query = new Dictionary<string, string>
        {
            ["client_id"] = _config[ClientIdKey]!,
            ["redirect_uri"] = CallbackUri(ctx),
            ["response_type"] = "code",
            ["scope"] = "openid profile " + BotAccessScope,
            ["state"] = state,
            ["nonce"] = nonce,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
        };
        return Results.Redirect(Issuer + "/auth?" + string.Join('&', query.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}")));
    }

    internal async Task<IResult> CallbackAsync(
        HttpContext ctx,
        IHttpClientFactory http,
        ITelegramKeyAccounts keyAccounts,
        IPlatformTelegramBindingRepository bindings,
        ITelegramSignInRegistration registration,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        IReleaseFlagGate releaseFlags,
        ILogger<TelegramOidcSignIn> logger,
        CancellationToken ct)
    {
        if (!releaseFlags.IsEnabled(ReleaseFlags.AccountTelegramSignIn) || !releaseFlags.IsEnabled(ReleaseFlags.AccountTelegramOidc) || !IsConfigured)
            return Results.Redirect("/account/sign-in?error=telegram_unavailable");

        var flow = ReadFlow(ctx);
        ctx.Response.Cookies.Delete(FlowCookie);
        if (flow is null)
            return Results.Redirect("/account/sign-in?error=telegram_session_lost");

        var query = ctx.Request.Query;
        var code = query["code"].ToString();
        if (query["error"].ToString().Length > 0 || code.Length == 0)
            return Results.Redirect("/account/sign-in?error=telegram_link_expired");

        if (!FixedEquals(query["state"].ToString(), flow.Value.State))
            return Results.Redirect("/account/sign-in?error=telegram_session_lost");

        var clientId = _config[ClientIdKey]!;
        var exchanged = await ExchangeAsync(http.CreateClient(nameof(TelegramOidcSignIn)), ctx, clientId, _config[ClientSecretKey]!, code, flow.Value.Verifier, logger, ct).ConfigureAwait(false);
        if (exchanged is null)
            return Results.Redirect("/account/sign-in?error=telegram_link_expired");

        var discovery = await Discovery.GetConfigurationAsync(ct).ConfigureAwait(false);
        var identity = await ValidateAsync(exchanged.IdToken, clientId, discovery.SigningKeys, flow.Value.Nonce, _clock.GetUtcNow()).ConfigureAwait(false);
        if (identity is not { } verified)
        {
            logger.LogWarning("A Telegram ID token was refused at the callback");
            return Results.Redirect("/account/sign-in?error=telegram_link_expired");
        }

        var telegramUserId = verified.TelegramUserId;

        // An account is found the way the code door finds it (an active binding), then by the `tg-` key (DEC-432 item 9): one Telegram is the key of one account only.
        FlowOSUser? user = null;
        var binding = await bindings.FindActiveByTelegramUserIdAsync(telegramUserId, ct).ConfigureAwait(false);
        if (binding is not null)
            user = await userManager.FindByIdAsync(binding.ActorId.Value.ToString()).ConfigureAwait(false);
        else if (await keyAccounts.AccountKeyedByAsync(telegramUserId, ct).ConfigureAwait(false) is { } keyedId)
            user = await userManager.FindByIdAsync(keyedId.ToString()).ConfigureAwait(false);

        var isNew = false;
        if (user is null)
        {
            // A person with no account is born by their Telegram id only where the key-without-phone path is open (DEC-432); otherwise the code door's contact step is the only birth,
            // and this door has no contact to give it.
            if (!releaseFlags.IsEnabled(ReleaseFlags.AccountKeyWithoutPhone))
                return Results.Redirect("/account/sign-in?error=telegram_no_account");

            // The private chat of a user is the user id. Written only when Telegram says the person granted `telegram:bot_access`; a missing scope is no binding, not a guess.
            long? chatId = exchanged.GrantsBotAccess ? telegramUserId : null;
            var outcome = await registration.BirthByOidcAsync(telegramUserId, chatId, verified.Name, ct).ConfigureAwait(false);
            if (outcome != TelegramSignInOutcome.Completed)
                return Results.Redirect("/account/sign-in?error=telegram_no_account");

            user = await userManager.FindByNameAsync(FlowOSUser.TelegramKey(telegramUserId)).ConfigureAwait(false);
            isNew = true;
        }

        if (user is null)
            return Results.Redirect("/account/sign-in?error=telegram_no_account");

        // #12539 — an account born with Telegram's own name needs no name gate.
        return await TelegramSignInEndpoints.FinishSignInAsync(ctx, signInManager, user, isNew, named: isNew && verified.Name is not null).ConfigureAwait(false);
    }

    /// <summary>Validates the ID token and answers the Telegram user id (the `id` claim, never `sub`) with the usable `name` the `profile` scope gives (#12539; null when there is
    /// none), or null for any refusal: bad signature, wrong `iss`, wrong `aud`, expired, a `nonce` that is missing or different, or no numeric `id`.</summary>
    internal static async Task<TelegramIdToken?> ValidateAsync(
        string idToken, string clientId, IEnumerable<SecurityKey> signingKeys, string expectedNonce, DateTimeOffset now)
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuer = Issuer,
            ValidAudience = clientId,
            IssuerSigningKeys = signingKeys,
            ValidateLifetime = true,
            ClockSkew = ClockSkew,
            LifetimeValidator = (notBefore, expires, _, _) =>
                (notBefore is null || notBefore.Value <= now.UtcDateTime + ClockSkew) && expires is not null && expires.Value + ClockSkew >= now.UtcDateTime,
        }).ConfigureAwait(false);
        if (!result.IsValid)
            return null;

        var token = (JsonWebToken)result.SecurityToken;

        // The spike measured that Telegram returns the nonce; a token without one is refused, as one with a different one is.
        if (!token.TryGetPayloadValue<string>("nonce", out var nonce) || !FixedEquals(nonce, expectedNonce))
            return null;

        if (!token.TryGetPayloadValue<long>("id", out var id) || id <= 0)
            return null;

        return new TelegramIdToken(id, FlowOS.Web.Account.AccountEndpoints.UsableProviderName(token.TryGetPayloadValue<string>("name", out var name) ? name : null));
    }

    private static async Task<TokenResponse?> ExchangeAsync(
        HttpClient client, HttpContext ctx, string clientId, string secret, string code, string verifier, ILogger logger, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Issuer + "/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = CallbackUri(ctx),
                ["client_id"] = clientId,
                ["code_verifier"] = verifier,
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Uri.EscapeDataString(clientId)}:{Uri.EscapeDataString(secret)}")));

        using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            // The status only — never the body, which can carry a token.
            logger.LogWarning("Telegram's token endpoint answered HTTP {Status}", (int)response.StatusCode);
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            if (!json.RootElement.TryGetProperty("id_token", out var idToken) || idToken.GetString() is not { Length: > 0 } raw)
                return null;

            var scope = json.RootElement.TryGetProperty("scope", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            return new TokenResponse(raw, scope is not null && scope.Split(' ').Contains(BotAccessScope, StringComparer.Ordinal));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private (string State, string Verifier, string Nonce)? ReadFlow(HttpContext ctx)
    {
        if (!ctx.Request.Cookies.TryGetValue(FlowCookie, out var cookie))
            return null;

        string raw;
        try
        {
            raw = Protector().Unprotect(cookie);
        }
        catch (CryptographicException)
        {
            return null;
        }

        if (raw.Split('|') is not [var state, var verifier, var nonce, var issuedAt]
            || !long.TryParse(issuedAt, NumberStyles.None, CultureInfo.InvariantCulture, out var issued)
            || _clock.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(issued) > FlowLifetime)
            return null;

        return (state, verifier, nonce);
    }

    private IDataProtector Protector() => _dataProtection.CreateProtector(ProtectorPurpose);

    private static bool FixedEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

    private static string CallbackUri(HttpContext ctx) => $"{ctx.Request.Scheme}://{ctx.Request.Host}{CallbackPath}";

    private static string RandomToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    private sealed record TokenResponse(string IdToken, bool GrantsBotAccess);

    internal sealed record TelegramIdToken(long TelegramUserId, string? Name);
}
