// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Web;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Infrastructure.Zoom;
using FlowOS.Web.Components;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Integrations;

// Zoom Z1 (#10373) — the person's own Zoom connection, the OAuth redirect half (boards TeachZoom*). Plain minimal-API endpoints, as the Google and Instagram ones: Zoom's consent page is a real
// full-page navigation, not a Blazor circuit; the CSRF state is a cookie. The paths are the ones zoom-integrations-setup.md reserves and the owner registers in the Zoom app:
// /connect/practitioner-zoom/callback — change them only together with that file. The outcome goes back to «Викладання» as `zoom=` (and `reason=`), where its sheet opens for it.
internal static class ZoomConnectEndpoints
{
    private const string StateCookieName = "fw_zoom_oauth_state";
    private const string CookiePath = "/connect/practitioner-zoom";
    private const string ReturnPath = "/settings?place=teach";

    internal static IEndpointRouteBuilder MapZoomConnectEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(CookiePath).RequireAuthorization();
        group.MapGet("/start", StartAsync);
        group.MapGet("/callback", CallbackAsync);
        return endpoints;
    }

    private static IResult StartAsync(HttpRequest request, HttpResponse response, IZoomClient zoom, IOptions<ZoomOptions> options, IConfiguration configuration)
    {
        if (!zoom.IsEnabled)
            return Results.NotFound();
        if (!TryGetActorId(request.HttpContext.User, out _))
            return Results.Forbid();
        if (!IsConfigured(options))
            return Results.Redirect(Return("unconfigured"));

        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        response.Cookies.Append(StateCookieName, state, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            MaxAge = TimeSpan.FromMinutes(10),
            Path = CookiePath,
        });

        // No `scope`: a Zoom general app grants the scopes set on the app itself (zoom-integrations-setup.md), not the ones asked for here.
        var query = HttpUtility.ParseQueryString(string.Empty);
        query["response_type"] = "code";
        query["client_id"] = options.Value.ClientId;
        query["redirect_uri"] = BuildCallbackUri(request, configuration);
        query["state"] = state;
        return Results.Redirect($"https://zoom.us/oauth/authorize?{query}");
    }

    private static async Task<IResult> CallbackAsync(
        HttpRequest request, HttpResponse response, IZoomClient zoom, ConnectZoomHandler connect, TimeProvider time,
        IOptions<ZoomOptions> options, IConfiguration configuration, CancellationToken cancellationToken)
    {
        if (!zoom.IsEnabled)
            return Results.NotFound();
        if (!TryGetActorId(request.HttpContext.User, out var actorId))
            return Results.Forbid();
        if (!IsConfigured(options))
            return Results.Redirect(Return("unconfigured"));

        var expectedState = request.Cookies[StateCookieName];
        response.Cookies.Delete(StateCookieName, new CookieOptions { Path = CookiePath });

        // A state that does not match means this is not OUR redirect: refuse before the code goes anywhere near the exchange.
        if (string.IsNullOrWhiteSpace(expectedState) || !string.Equals(expectedState, request.Query["state"].ToString(), StringComparison.Ordinal))
            return Results.Redirect(Return("error", "session"));

        if (!string.IsNullOrEmpty(request.Query["error"].ToString()))
            return Results.Redirect(Return("error", "declined"));

        var code = request.Query["code"].ToString();
        if (string.IsNullOrWhiteSpace(code))
            return Results.Redirect(Return("error", "refused"));

        try
        {
            await connect.HandleAsync(new ConnectZoomCommand(actorId, code, BuildCallbackUri(request, configuration), time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            return Results.Redirect(Return("error", "refused"));
        }

        return Results.Redirect(Return("connected"));
    }

    private static string Return(string outcome, string? reason = null)
        => $"{ReturnPath}&zoom={outcome}" + (reason is null ? string.Empty : $"&reason={reason}");

    private static bool IsConfigured(IOptions<ZoomOptions> options)
        => !string.IsNullOrWhiteSpace(options.Value.ClientId) && !string.IsNullOrWhiteSpace(options.Value.ClientSecret);

    // Same shape as the Google endpoints: `Zoom:RedirectBaseUrl` when set, the request's own scheme and host otherwise (correct only behind a proxy that forwards them faithfully).
    private static string BuildCallbackUri(HttpRequest request, IConfiguration configuration)
    {
        var configuredBase = configuration["Zoom:RedirectBaseUrl"];
        var baseUrl = string.IsNullOrWhiteSpace(configuredBase) ? $"{request.Scheme}://{request.Host}" : configuredBase.TrimEnd('/');
        return $"{baseUrl}{CookiePath}/callback";
    }

    private static bool TryGetActorId(System.Security.Claims.ClaimsPrincipal user, out PlatformActorId actorId)
    {
        var value = user.FindFirst(FlowClaimTypes.PlatformActorId)?.Value;
        if (value is not null && Guid.TryParse(value, out var guid))
        {
            actorId = new PlatformActorId(guid);
            return true;
        }

        actorId = default;
        return false;
    }
}
