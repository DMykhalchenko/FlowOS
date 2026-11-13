// SPDX-License-Identifier: Apache-2.0
using System.Web;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.OAuth;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.OAuth;
using FlowOS.Modules.Integrations.Infrastructure.OAuth;
using FlowOS.Web.Admin;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Integrations;

// #10258 (G4, google-integration-v2.md §5) — the space's Google Business Profile connect. The same round trip as
// IntegrationsGoogleConnectEndpoints (the studio's calendar), with its own callback: scope business.manage, capability
// BusinessProfile, no secondary calendar to create. Behind Release.Integrations.GoogleBusinessProfile: until Google approves
// the Business Profile API access request the quota is zero, so a connected profile could not be read; with the flag off both
// legs answer 404 as if the route did not exist. Gated by the same Host-role policy as the calendar connect — the profile
// belongs to the space, not to whoever happens to hold the session.
internal static class IntegrationsGoogleBusinessConnectEndpoints
{
    private const string SettingsReturnPath = "/admin/settings?active=integrations";
    private const string UnconfiguredReturnUrl = SettingsReturnPath + "&google=unconfigured";
    private const string BusinessScope = "https://www.googleapis.com/auth/business.manage";
    private static readonly TimeSpan StateTtl = TimeSpan.FromMinutes(10);

    internal static IEndpointRouteBuilder MapIntegrationsGoogleBusinessConnectEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/connect/integrations/google-business")
            .RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapGet("/start", StartAsync);
        group.MapGet("/callback", CallbackAsync);

        return endpoints;
    }

    private static async Task<IResult> StartAsync(
        HttpRequest request,
        IReleaseFlagGate flags,
        IOAuthStateStore stateStore,
        IOptions<GoogleOAuthOptions> options,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.IntegrationsGoogleBusinessProfile))
            return Results.NotFound();

        if (!TenantIntegrationAdminEndpoints.TryGetTenantId(request.HttpContext.User, out _))
            return Results.Redirect($"{SettingsReturnPath}&google=error&reason=session&cap=business");

        if (!IsGoogleOAuthConfigured(options))
            return Results.Redirect(UnconfiguredReturnUrl);

        var state = OAuthState.Generate(StateTtl);
        await stateStore.StoreAsync(state, cancellationToken).ConfigureAwait(false);

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["client_id"] = options.Value.ClientId;
        query["redirect_uri"] = BuildCallbackUri(request, configuration);
        query["state"] = state.Value;
        query["response_type"] = "code";
        // openid: the id_token carries the Google account "sub" ExternalAccount.Connect needs as its reference.
        // access_type=offline + prompt=consent: a refresh token is issued only on the first consent without both, so a
        // reconnect after a revoke would come back access-token-only.
        query["scope"] = $"openid {BusinessScope}";
        query["access_type"] = "offline";
        query["prompt"] = "consent";

        return Results.Redirect($"https://accounts.google.com/o/oauth2/v2/auth?{query}");
    }

    private static async Task<IResult> CallbackAsync(
        HttpRequest request,
        IReleaseFlagGate flags,
        IGoogleOAuthClient oauth,
        ConnectExternalProviderHandler handler,
        IGoogleBusinessImportClient import,
        TimeProvider time,
        IOptions<GoogleOAuthOptions> options,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.IntegrationsGoogleBusinessProfile))
            return Results.NotFound();

        if (!TenantIntegrationAdminEndpoints.TryGetTenantId(request.HttpContext.User, out var tenantId))
            return Results.Redirect($"{SettingsReturnPath}&google=error&reason=session&cap=business");

        if (!IsGoogleOAuthConfigured(options))
            return Results.Redirect(UnconfiguredReturnUrl);

        var code = request.Query["code"].ToString();
        var stateValue = request.Query["state"].ToString();

        if (!string.IsNullOrEmpty(request.Query["error"].ToString()))
            return Results.Redirect($"{SettingsReturnPath}&google=error&reason=declined&cap=business");

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(stateValue))
            return Results.Redirect($"{SettingsReturnPath}&google=error&reason=session&cap=business");

        var now = time.GetUtcNow();

        try
        {
            var tokens = await oauth.ExchangeCodeAsync(code, BuildCallbackUri(request, configuration), cancellationToken).ConfigureAwait(false);

            // ConnectExternalProviderHandler consumes and validates the state (expiry included) — one place decides.
            await handler.HandleAsync(
                new ConnectExternalProviderCommand(
                    tenantId, ExternalProvider.Google, ExternalCapability.BusinessProfile,
                    stateValue, tokens.ExternalAccountReference!, tokens.AccessToken, tokens.RefreshToken,
                    now.AddSeconds(tokens.ExpiresInSeconds), GetUserId(request), now),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            return Results.Redirect($"{SettingsReturnPath}&google=error&reason=refused&cap=business");
        }

        // The intro of the connect sheet promises it: the profile's «Записатися» link leads to the space page. Best effort — the Business
        // Profile API answers 403/429 until Google approves the access request, and a space with no profile yet has nothing to point;
        // either way the connection stands and the settings page says the link was not changed.
        var booking = "failed";
        try
        {
            if (await import.SetBookingLinkAsync(tenantId, $"{request.Scheme}://{request.Host}/", cancellationToken).ConfigureAwait(false))
                booking = "set";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
        }

        return Results.Redirect($"{SettingsReturnPath}&google=connected&cap=business&booking={booking}");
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

        return $"{baseUrl}/connect/integrations/google-business/callback";
    }

    private static Guid GetUserId(HttpRequest request)
    {
        var value = request.HttpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(value, out var userId) ? userId : Guid.Empty;
    }
}
