// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Web;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Practitioner.Infrastructure;
using FlowOS.Web.Components;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Practitioner;

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001 (#4416) — Pattern B's OAuth-redirect half,
// following MessengerPageConnectEndpoints (#3709)'s convention closely: plain minimal-API endpoints (a
// Google consent dialog needs a real full-page navigation, not a Blazor circuit), per-request DI scope,
// cookie-based CSRF state rather than a server-side store — deliberately NOT the Integrations module's
// InMemoryOAuthStateStore pattern (that one is flagged #3026-not-durable-across-restarts and, more to
// the point, this module cannot reference it at all: cross-module reference is forbidden). Gated by
// plain authentication + presence of the platform_actor_id claim (every authenticated actor carries one;
// there is no separate "is a practitioner" policy to check at this layer — a non-practitioner initiating
// simply creates a PractitionerIntegration row nobody's UI will ever surface, which is harmless).
internal static class PractitionerGoogleCalendarConnectEndpoints
{
    private const string StateCookieName = "fw_pract_gcal_oauth_state";
    // #4399 names its settings-ring category "googleCalendar" (GoogleCalendarSettingsBody) — every
    // redirect back from this OAuth round-trip lands on that tab, matching MessengerPageConnectEndpoints'
    // `active=messenger` convention.
    private const string SettingsReturnPath = "/practitioner/settings?active=googleCalendar";
    private const string UnconfiguredReturnUrl = SettingsReturnPath + "&gcal=unconfigured";

    internal static IEndpointRouteBuilder MapPractitionerGoogleCalendarConnectEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/connect/practitioner-google-calendar").RequireAuthorization();

        group.MapGet("/start", StartAsync);
        group.MapGet("/callback", CallbackAsync);

        return endpoints;
    }

    private static async Task<IResult> StartAsync(
        HttpRequest request,
        HttpResponse response,
        InitiatePractitionerOAuthHandler handler,
        IOptions<GoogleOAuthOptions> options,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(request.HttpContext.User, out var actorId))
            return Results.Forbid();

        if (!IsGoogleOAuthConfigured(options))
            return Results.Redirect(UnconfiguredReturnUrl);

        await handler.HandleAsync(
            new InitiatePractitionerOAuthCommand(actorId, PractitionerIntegrationProvider.GoogleCalendar), cancellationToken)
            .ConfigureAwait(false);

        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        response.Cookies.Append(StateCookieName, state, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            MaxAge = TimeSpan.FromMinutes(10),
            Path = "/connect/practitioner-google-calendar",
        });

        var redirectUri = BuildCallbackUri(request, configuration);

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["client_id"] = options.Value.ClientId;
        query["redirect_uri"] = redirectUri;
        query["state"] = state;
        query["response_type"] = "code";
        // G3 (#10257): two non-sensitive scopes instead of calendar.events — calendar.app.created (FlowOS
        // writes only to a secondary calendar it creates itself) and calendar.freebusy (availability, no
        // event details). Never the full calendar scope. access_type=offline + prompt=consent: without both,
        // Google issues a refresh token only on a practitioner's very FIRST consent ever — a later
        // re-connect after a revoke would silently come back access-token-only and un-refreshable.
        query["scope"] = "https://www.googleapis.com/auth/calendar.app.created https://www.googleapis.com/auth/calendar.freebusy";
        query["access_type"] = "offline";
        query["prompt"] = "consent";

        return Results.Redirect($"https://accounts.google.com/o/oauth2/v2/auth?{query}");
    }

    private static async Task<IResult> CallbackAsync(
        HttpRequest request,
        HttpResponse response,
        HandlePractitionerOAuthCallbackHandler handler,
        PractitionerFlowOsCalendar flowOsCalendar,
        IOptions<GoogleOAuthOptions> options,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(request.HttpContext.User, out var actorId))
            return Results.Forbid();

        // Same refusal as StartAsync, and not merely for symmetry: GoogleOAuthClient signs the exchange
        // with both ClientId and ClientSecret, so without them this leg cannot succeed either — and a
        // callback can arrive on a deployment whose credentials were removed after the dialog opened.
        if (!IsGoogleOAuthConfigured(options))
            return Results.Redirect(UnconfiguredReturnUrl);

        var expectedState = request.Cookies[StateCookieName];
        response.Cookies.Delete(StateCookieName, new CookieOptions { Path = "/connect/practitioner-google-calendar" });

        var code = request.Query["code"].ToString();
        var state = request.Query["state"].ToString();
        var providerError = request.Query["error"].ToString();

        if (string.IsNullOrWhiteSpace(expectedState) || !string.Equals(expectedState, state, StringComparison.Ordinal))
        {
            // A state mismatch means this request cannot be trusted as OUR redirect at all — refuse
            // before calling into the domain, never feed an untrusted code into the exchange.
            return Results.Redirect($"{SettingsReturnPath}&gcal=error");
        }

        var redirectUri = BuildCallbackUri(request, configuration);
        var providerDenied = !string.IsNullOrEmpty(providerError);

        try
        {
            await handler.HandleAsync(
                new HandlePractitionerOAuthCallbackCommand(
                    actorId, PractitionerIntegrationProvider.GoogleCalendar, code, providerDenied, redirectUri),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // Domain/adapter refusal (no Connecting row, exchange rejected, provider error, …) — same
            // honesty rule #3708/#3709's callbacks follow: an inline error, never a half-connected
            // artifact. The aggregate itself is already left Failed by the handler before this is thrown.
            return Results.Redirect($"{SettingsReturnPath}&gcal=error");
        }

        if (providerDenied || string.IsNullOrWhiteSpace(code))
            return Results.Redirect($"{SettingsReturnPath}&gcal=error");

        try
        {
            await flowOsCalendar.EnsureForActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Best effort by design: the first push creates the calendar if this did not.
        }

        return Results.Redirect($"{SettingsReturnPath}&gcal=connected");
    }

    private static bool IsGoogleOAuthConfigured(IOptions<GoogleOAuthOptions> options)
        => !string.IsNullOrWhiteSpace(options.Value.ClientId)
        && !string.IsNullOrWhiteSpace(options.Value.ClientSecret);

    private static string BuildCallbackUri(HttpRequest request, IConfiguration configuration)
    {
        var configuredBase = configuration["GoogleOAuth:RedirectBaseUrl"];
        var baseUrl = string.IsNullOrWhiteSpace(configuredBase)
            ? $"{request.Scheme}://{request.Host}"
            : configuredBase.TrimEnd('/');

        return $"{baseUrl}/connect/practitioner-google-calendar/callback";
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
