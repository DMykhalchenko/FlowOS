using System.Security.Claims;
using System.Security.Cryptography;
using System.Web;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Infrastructure;
using FlowOS.Web.Components;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Messenger;

// The OAuth-redirect half of #3708. Deliberately plain minimal-API endpoints, not Blazor: a Meta consent
// dialog needs a real full-page navigation, and the callback is a browser redirect Meta drives — neither
// fits inside a circuit. Each request already gets its own DI scope (no IServiceScopeFactory dance here —
// that pattern in MessengerConnectClient exists only for the Blazor CIRCUIT's shared scope, #2453).
internal static class MessengerConnectEndpoints
{
    private const string StateCookiePrefix = "fw_msgr_oauth_state_";
    private const string SettingsReturnPath = "/me/settings";

    internal static IEndpointRouteBuilder MapMessengerConnectEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/connect/messenger").RequireAuthorization();

        group.MapGet("/{surface}/start", StartAsync);
        group.MapGet("/{surface}/callback", CallbackAsync);

        return endpoints;
    }

    private static IResult StartAsync(
        string surface,
        ClaimsPrincipal user,
        HttpRequest request,
        HttpResponse response,
        IOptions<MetaAppOptions> options,
        IConfiguration configuration)
    {
        if (!TryParseSurface(surface, out var parsed))
            return Results.NotFound();

        if (!TryGetActorId(user, out _))
            return Results.Forbid();

        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        response.Cookies.Append(StateCookiePrefix + surface, state, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            MaxAge = TimeSpan.FromMinutes(10),
            Path = "/connect/messenger",
        });

        var redirectUri = BuildCallbackUri(request, configuration, surface);

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["client_id"] = options.Value.AppId;
        query["redirect_uri"] = redirectUri;
        query["state"] = state;
        query["response_type"] = "code";
        // Incremental, minimal scope (meta-integration-blueprint.md) — a login-style connect requests
        // nothing beyond the standard profile read; no Page/Lead/messaging scope is bundled at sign-in.
        query["scope"] = "public_profile";

        return Results.Redirect($"https://www.facebook.com/v19.0/dialog/oauth?{query}");
    }

    private static async Task<IResult> CallbackAsync(
        string surface,
        ClaimsPrincipal user,
        HttpRequest request,
        HttpResponse response,
        CompleteMessengerPersonConnectHandler handler,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!TryParseSurface(surface, out var parsedSurface))
            return Results.NotFound();

        var cookieName = StateCookiePrefix + surface;
        var expectedState = request.Cookies[cookieName];
        response.Cookies.Delete(cookieName, new CookieOptions { Path = "/connect/messenger" });

        var code = request.Query["code"].ToString();
        var state = request.Query["state"].ToString();
        var providerError = request.Query["error"].ToString();

        if (!string.IsNullOrEmpty(providerError)
            || string.IsNullOrWhiteSpace(code)
            || string.IsNullOrWhiteSpace(expectedState)
            || !string.Equals(expectedState, state, StringComparison.Ordinal))
        {
            return Results.Redirect($"{SettingsReturnPath}?active=notifications&messenger=error");
        }

        if (!TryGetTenantAndActor(user, out var tenantId, out var actorId))
            return Results.Redirect($"{SettingsReturnPath}?active=notifications&messenger=error");

        var redirectUri = BuildCallbackUri(request, configuration, surface);

        try
        {
            await handler.HandleAsync(
                new CompleteMessengerPersonConnectCommand(tenantId, actorId, parsedSurface, code, redirectUri),
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // Domain/adapter refusal (no page connected, exchange rejected, already active, …) — AC4
            // requires an inline error, never a Pending/partial binding artifact, which is exactly what
            // NOT catching here would risk leaking as an unhandled-exception page instead.
            return Results.Redirect($"{SettingsReturnPath}?active=notifications&messenger=error");
        }

        return Results.Redirect($"{SettingsReturnPath}?active=notifications&messenger=connected");
    }

    private static string BuildCallbackUri(HttpRequest request, IConfiguration configuration, string surface)
    {
        var configuredBase = configuration["Meta:OAuthRedirectBaseUrl"];
        var baseUrl = string.IsNullOrWhiteSpace(configuredBase)
            ? $"{request.Scheme}://{request.Host}"
            : configuredBase.TrimEnd('/');

        return $"{baseUrl}/connect/messenger/{surface}/callback";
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

    private static bool TryGetActorId(ClaimsPrincipal user, out Guid actorId)
    {
        var actorValue = user.FindFirst(FlowClaimTypes.PlatformActorId)?.Value;
        return Guid.TryParse(actorValue, out actorId);
    }

    private static bool TryGetTenantAndActor(ClaimsPrincipal user, out TenantId tenantId, out PlatformActorId actorId)
    {
        tenantId = default;
        actorId = default;

        if (!TryGetActorId(user, out var actorGuid))
            return false;

        var tenantValue = user.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value
            ?? user.FindFirst(FlowClaimTypes.TenantIdCamelCase)?.Value;
        if (!Guid.TryParse(tenantValue, out var tenantGuid))
            return false;

        tenantId = new TenantId(tenantGuid);
        actorId = new PlatformActorId(actorGuid);
        return true;
    }
}
