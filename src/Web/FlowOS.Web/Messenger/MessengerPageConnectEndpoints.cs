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
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!TryParseSurface(surface, out var parsedSurface))
            return Results.NotFound();

        if (!TenantIntegrationAdminEndpoints.TryGetTenantId(request.HttpContext.User, out var tenantId))
            return Results.Redirect($"{SettingsReturnPath}?active=messenger&messenger=error");

        var cookieName = StateCookiePrefix + surface;
        var expectedState = request.Cookies[cookieName];
        response.Cookies.Delete(cookieName, new CookieOptions { Path = "/connect/messenger-page" });

        var code = request.Query["code"].ToString();
        var state = request.Query["state"].ToString();
        var providerError = request.Query["error"].ToString();

        if (!string.IsNullOrEmpty(providerError)
            || string.IsNullOrWhiteSpace(code)
            || string.IsNullOrWhiteSpace(expectedState)
            || !string.Equals(expectedState, state, StringComparison.Ordinal))
        {
            return Results.Redirect($"{SettingsReturnPath}?active=messenger&messenger=error");
        }

        var redirectUri = BuildCallbackUri(request, configuration, surface);

        try
        {
            await handler.HandleAsync(
                new CompleteMessengerPageConnectCommand(tenantId, parsedSurface, code, redirectUri),
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // Domain/adapter refusal (no manageable page, exchange rejected, provider error, …) — same
            // honesty rule #3708's callback follows: an inline error, never a half-connected artifact.
            return Results.Redirect($"{SettingsReturnPath}?active=messenger&messenger=error");
        }

        return Results.Redirect($"{SettingsReturnPath}?active=messenger&messenger=connected");
    }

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
