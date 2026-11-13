// SPDX-License-Identifier: Apache-2.0
using System.Web;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Application.OAuth;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.OAuth;
using FlowOS.Modules.Integrations.Infrastructure.OAuth;
using FlowOS.Web.Admin;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Integrations;

// #3173 — Pattern A (tenant/studio) Google Calendar connect. Follows MessengerPageConnectEndpoints
// (#3709) and PractitionerGoogleCalendarConnectEndpoints (#4416)'s convention closely: plain minimal-API
// endpoints (a Google consent dialog needs a real full-page navigation, not a Blazor circuit), refuse-if-
// unconfigured before building the dialog URL, InvalidOperationException from the handler becomes an
// inline redirect error rather than a 500. Two deliberate departures from both precedents:
//   - Gated by TenantIntegrationAdminEndpoints.PolicyName (Host role) rather than plain authentication —
//     this connects the STUDIO's calendar, same authorization boundary as Revoke on the same tab.
//   - CSRF state goes through the module's own IOAuthStateStore (now durable, #3173's own AC), not a
//     cookie — Messenger/Practitioner used cookies specifically because that store was non-durable and/or
//     cross-module reference was forbidden; neither reason applies from inside this module, and making
//     the store durable only pays off if something actually uses it.
internal static class IntegrationsGoogleConnectEndpoints
{
    private const string SettingsReturnPath = "/admin/settings?active=integrations";
    private const string UnconfiguredReturnUrl = SettingsReturnPath + "&google=unconfigured";
    private static readonly TimeSpan StateTtl = TimeSpan.FromMinutes(10);

    internal static IEndpointRouteBuilder MapIntegrationsGoogleConnectEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/connect/integrations/google-calendar")
            .RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapGet("/start", StartAsync);
        group.MapGet("/callback", CallbackAsync);

        return endpoints;
    }

    private static async Task<IResult> StartAsync(
        HttpRequest request,
        IOAuthStateStore stateStore,
        IOptions<GoogleOAuthOptions> options,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!TenantIntegrationAdminEndpoints.TryGetTenantId(request.HttpContext.User, out _))
            return Results.Redirect($"{SettingsReturnPath}&google=error&reason=session");

        if (!IsGoogleOAuthConfigured(options))
            return Results.Redirect(UnconfiguredReturnUrl);

        var state = OAuthState.Generate(StateTtl);
        await stateStore.StoreAsync(state, cancellationToken).ConfigureAwait(false);

        var redirectUri = BuildCallbackUri(request, configuration);

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["client_id"] = options.Value.ClientId;
        query["redirect_uri"] = redirectUri;
        query["state"] = state.Value;
        query["response_type"] = "code";
        // openid: id_token carries the Google account "sub" ExternalAccount.Connect requires as its
        // externalAccountReference (GoogleOAuthClient.ExchangeCodeAsync) — the tenant Pattern A flow has
        // no other source for it, unlike Practitioner's Pattern B (a practitioner's own integration is
        // keyed by actor, not by a Google account id). G3b (#10278): calendar.app.created instead of
        // calendar.events — non-sensitive; FlowOS writes only to a secondary calendar it creates. access_type=offline +
        // prompt=consent: without both, Google issues a refresh token only on a tenant's very FIRST
        // consent ever — a later reconnect after a revoke would silently come back access-token-only.
        query["scope"] = "openid https://www.googleapis.com/auth/calendar.app.created";
        query["access_type"] = "offline";
        query["prompt"] = "consent";

        return Results.Redirect($"https://accounts.google.com/o/oauth2/v2/auth?{query}");
    }

    private static async Task<IResult> CallbackAsync(
        HttpRequest request,
        IOAuthStateStore stateStore,
        IGoogleOAuthClient oauth,
        ConnectExternalProviderHandler handler,
        EnsureTenantFlowOsCalendarHandler ensureCalendar,
        IOptions<GoogleOAuthOptions> options,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!TenantIntegrationAdminEndpoints.TryGetTenantId(request.HttpContext.User, out var tenantId))
            return Results.Redirect($"{SettingsReturnPath}&google=error&reason=session");

        // Same refusal as StartAsync, and not merely for symmetry: GoogleOAuthClient signs the exchange
        // with both ClientId and ClientSecret, so without them this leg cannot succeed either — and a
        // callback can arrive on a deployment whose credentials were removed after the dialog opened.
        if (!IsGoogleOAuthConfigured(options))
            return Results.Redirect(UnconfiguredReturnUrl);

        var code = request.Query["code"].ToString();
        var stateValue = request.Query["state"].ToString();
        var providerError = request.Query["error"].ToString();

        if (!string.IsNullOrEmpty(providerError))
            return Results.Redirect($"{SettingsReturnPath}&google=error&reason=declined");

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(stateValue))
            return Results.Redirect($"{SettingsReturnPath}&google=error&reason=session");

        var now = DateTimeOffset.UtcNow;

        try
        {
            var redirectUri = BuildCallbackUri(request, configuration);
            var tokens = await oauth.ExchangeCodeAsync(code, redirectUri, cancellationToken).ConfigureAwait(false);

            // ConnectExternalProviderHandler itself consumes and validates the state (expiry included) —
            // not re-checked here, so there is exactly one place that decides whether a state is usable.
            await handler.HandleAsync(
                new ConnectExternalProviderCommand(
                    tenantId, ExternalProvider.Google, ExternalCapability.CalendarSync,
                    stateValue, tokens.ExternalAccountReference!, tokens.AccessToken, tokens.RefreshToken,
                    now.AddSeconds(tokens.ExpiresInSeconds), GetUserId(request), now, UsesAppCalendar: true),
                cancellationToken).ConfigureAwait(false);

            try
            {
                await ensureCalendar.HandleAsync(new EnsureTenantFlowOsCalendarCommand(tenantId), cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException)
            {
                // Best effort by design: the first sync creates the calendar if this did not.
            }
        }
        catch (InvalidOperationException)
        {
            // Domain/adapter refusal (state invalid/expired, exchange rejected, no subject, …) — same
            // honesty rule the Messenger/Practitioner callbacks follow: an inline error, never a
            // half-connected artifact.
            return Results.Redirect($"{SettingsReturnPath}&google=error&reason=refused");
        }

        return Results.Redirect($"{SettingsReturnPath}&google=connected");
    }

    // #3970/#3842 lineage — a deployment with no Google OAuth client configured would otherwise build a
    // dialog URL carrying client_id=, and Google answers off FlowOS's own domain past every surface that
    // could explain what went wrong. Withdrawing the settings link is not enough: this is a plain
    // authorized GET a bookmark or stale tab still reaches.
    private static bool IsGoogleOAuthConfigured(IOptions<GoogleOAuthOptions> options)
        => !string.IsNullOrWhiteSpace(options.Value.ClientId)
        && !string.IsNullOrWhiteSpace(options.Value.ClientSecret);

    private static string BuildCallbackUri(HttpRequest request, IConfiguration configuration)
    {
        var configuredBase = configuration["GoogleOAuth:RedirectBaseUrl"];
        var baseUrl = string.IsNullOrWhiteSpace(configuredBase)
            ? $"{request.Scheme}://{request.Host}"
            : configuredBase.TrimEnd('/');

        return $"{baseUrl}/connect/integrations/google-calendar/callback";
    }

    private static Guid GetUserId(HttpRequest request)
    {
        var value = request.HttpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(value, out var userId) ? userId : Guid.Empty;
    }
}
