// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Web;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Infrastructure;
using FlowOS.Web.Admin;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Messenger;

// The OAuth-redirect half of #3709 — the studio-admin twin of MessengerConnectEndpoints (#3708). Same
// reasons for plain minimal-API endpoints over Blazor (a Meta consent dialog needs a real full-page
// navigation) and the same per-request DI scope (no IServiceScopeFactory dance — that pattern exists only
// for the Blazor circuit's shared scope, #2453). Gated by TenantIntegrationAdminEndpoints.PolicyName
// (Host role) — this connects the STUDIO's Page, not a person's own account.
internal static class MessengerPageConnectEndpoints
{
    private const string StateCookiePrefix = "fw_msgr_page_oauth_state_";
    private const string SettingsReturnPath = "/admin/settings";
    private const string UnconfiguredReturnUrl = SettingsReturnPath + "?active=messenger&messenger=unconfigured";

    internal static IEndpointRouteBuilder MapMessengerPageConnectEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/connect/messenger-page")
            .RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapGet("/{surface}/start", StartAsync);
        group.MapGet("/{surface}/callback", CallbackAsync);

        return endpoints;
    }

    private static IResult StartAsync(
        string surface,
        HttpRequest request,
        HttpResponse response,
        IOptions<MetaAppOptions> options,
        IConfiguration configuration)
    {
        if (!TryParseSurface(surface, out _))
            return Results.NotFound();

        if (!IsMetaAppConfigured(options))
            return Results.Redirect(UnconfiguredReturnUrl);

        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        response.Cookies.Append(StateCookiePrefix + surface, state, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            MaxAge = TimeSpan.FromMinutes(10),
            Path = "/connect/messenger-page",
        });

        var redirectUri = BuildCallbackUri(request, configuration, surface);

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["client_id"] = options.Value.AppId;
        query["redirect_uri"] = redirectUri;
        query["state"] = state;
        query["response_type"] = "code";
        // pages_show_list resolves GET /me/accounts (which Page the admin manages); pages_messaging is
        // what the connected Page's token needs for MetaGraphMessengerSender to actually send later
        // (#3710) — requested up front so a studio does not reconnect a second time once #3710 ships.
        query["scope"] = "pages_show_list,pages_messaging";

        return Results.Redirect($"https://www.facebook.com/v19.0/dialog/oauth?{query}");
    }

    private static async Task<IResult> CallbackAsync(
        string surface,
        HttpRequest request,
        HttpResponse response,
        CompleteMessengerPageConnectHandler handler,
        IOptions<MetaAppOptions> options,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (!TryParseSurface(surface, out var parsedSurface))
            return Results.NotFound();

        // The same refusal as StartAsync, and not merely for symmetry: MetaGraphOAuthClient signs the
        // exchange with both the App ID and the App Secret, so without them this leg cannot succeed either
        // — and a callback can arrive on a deployment whose credentials were removed after the dialog
        // opened.
        if (!IsMetaAppConfigured(options))
            return Results.Redirect(UnconfiguredReturnUrl);

        if (!TenantIntegrationAdminEndpoints.TryGetTenantId(request.HttpContext.User, out var tenantId))
            return Results.Redirect($"{SettingsReturnPath}?active=messenger&messenger=error&reason=session");

        var cookieName = StateCookiePrefix + surface;
        var expectedState = request.Cookies[cookieName];
        response.Cookies.Delete(cookieName, new CookieOptions { Path = "/connect/messenger-page" });

        var code = request.Query["code"].ToString();
        var state = request.Query["state"].ToString();
        var providerError = request.Query["error"].ToString();

        // #5626 — every failure below used to collapse into the same "messenger=error", so an admin (and
        // whoever triaged their report) could not tell "you clicked Cancel" from "your session expired,
        // try again" from "the platform's Meta App is misconfigured, this can't succeed on a retry" — the
        // last of which needs a platform admin, not another click. `reason` is read-only diagnostic
        // detail for MessengerSettingsBody; it changes no behaviour here.
        if (!string.IsNullOrEmpty(providerError))
            return Results.Redirect($"{SettingsReturnPath}?active=messenger&messenger=error&reason=declined");

        if (string.IsNullOrWhiteSpace(code)
            || string.IsNullOrWhiteSpace(expectedState)
            || !string.Equals(expectedState, state, StringComparison.Ordinal))
        {
            return Results.Redirect($"{SettingsReturnPath}?active=messenger&messenger=error&reason=session");
        }

        var redirectUri = BuildCallbackUri(request, configuration, surface);

        try
        {
            await handler.HandleAsync(
                new CompleteMessengerPageConnectCommand(tenantId, parsedSurface, code, redirectUri),
                cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            // #5374 — the refusal used to leave NO trace: an exchange, a profile read or a Pages read that Meta rejected all became the
            // same `reason=refused` redirect, so a platform admin told «Facebook відхилив підключення» had nothing to read. The KEY of the
            // refusal (messenger.meta_oauth_exchange_rejected / meta_profile_rejected / meta_pages_rejected / no manageable page) is the
            // domain's own code, never a token, a code or a secret, so it is safe to write.
            loggerFactory.CreateLogger("FlowOS.Messenger.PageConnect")
                .LogWarning("Messenger page connect refused for {Surface}: {RefusalKey}", surface, ex.Message);

            // Domain/adapter refusal (no manageable page, exchange rejected, …) — same honesty rule
            // #3708's callback follows: an inline error, never a half-connected artifact. Distinct reason
            // from "declined"/"session" above: this one will not clear on a retry, because it means the
            // Graph API itself rejected the exchange or reported no manageable Page.
            return Results.Redirect($"{SettingsReturnPath}?active=messenger&messenger=error&reason=refused");
        }

        return Results.Redirect($"{SettingsReturnPath}?active=messenger&messenger=connected");
    }

    // #3970 — a deployment with no Meta App at all (`Meta:AppId` unset, as staging was) would otherwise
    // build a dialog URL carrying `client_id=`, and Facebook answers «Недійсний ідентифікатор додатка» on
    // ITS OWN domain — past every FlowOS surface that could have explained what went wrong. #3842 already
    // ruled on this class for the social sign-in doors: an unconfigured provider door refuses in-app.
    // Withdrawing the settings link is not enough and never was — this is a plain authorized GET a
    // bookmark or a stale tab still reaches.
    //
    // BOTH halves, not just the one the dialog carries: MetaGraphOAuthClient.ExchangeCodeAsync signs the
    // code-for-token call with client_secret, so an AppId-without-AppSecret deployment would pass a
    // client_id check, open the dialog, take the admin's consent — and only then fail the exchange,
    // reporting a generic «could not connect» on a retry that can never succeed. Half-configured is the
    // likely state, not a hypothetical one: the two values arrive from different places (see
    // docs/operations/meta-integrations-setup.md §Step 4).
    private static bool IsMetaAppConfigured(IOptions<MetaAppOptions> options)
        => !string.IsNullOrWhiteSpace(options.Value.AppId)
        && !string.IsNullOrWhiteSpace(options.Value.AppSecret);

    private static string BuildCallbackUri(HttpRequest request, IConfiguration configuration, string surface)
    {
        var configuredBase = configuration["Meta:OAuthRedirectBaseUrl"];
        var baseUrl = string.IsNullOrWhiteSpace(configuredBase)
            ? $"{request.Scheme}://{request.Host}"
            : configuredBase.TrimEnd('/');

        return $"{baseUrl}/connect/messenger-page/{surface}/callback";
    }

    private static bool TryParseSurface(string value, out MessengerSurface surface)
    {
        switch (value)
        {
            case "facebook":
                surface = MessengerSurface.Facebook;
                return true;
            case "instagram":
                surface = MessengerSurface.Instagram;
                return true;
            default:
                surface = default;
                return false;
        }
    }
}
