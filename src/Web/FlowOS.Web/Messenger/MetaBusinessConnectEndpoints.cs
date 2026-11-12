// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Infrastructure;
using FlowOS.Web.Admin;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Messenger;

// Meta v2 L2 (#10243, meta-integration-v2.md §3.4) — the space's one «Facebook та Instagram» connect through Facebook Login for Business.
// The same door shape as MessengerPageConnectEndpoints (#3709): a full-page navigation to Meta, a state cookie, the Host-role policy, an
// unconfigured deployment refused in-app (#3970). What differs: no surface in the route (one consent connects the Page and its Instagram
// account), the dialog URL comes from MetaBusinessLoginDialog, and a refusal says WHICH cause it was, so the sheet can show the matching
// «Сторінок не знайдено» board instead of one generic error.
internal static class MetaBusinessConnectEndpoints
{
    private const string BasePath = "/connect/meta";
    private const string StateCookie = "fw_meta_business_oauth_state";
    private const string ReturnPath = "/settings?active=integrations";

    internal static IEndpointRouteBuilder MapMetaBusinessConnectEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(BasePath).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapGet("/start", Start);
        group.MapGet("/callback", CallbackAsync);

        return endpoints;
    }

    private static IResult Start(HttpRequest request, HttpResponse response, IOptions<MetaAppOptions> options, IConfiguration configuration)
    {
        if (!IsMetaAppConfigured(options.Value))
            return Results.Redirect(Return("unconfigured"));

        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        response.Cookies.Append(StateCookie, state, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            MaxAge = TimeSpan.FromMinutes(10),
            Path = BasePath,
        });

        return Results.Redirect(MetaBusinessLoginDialog.BuildUrl(options.Value, CallbackUri(request, configuration), state));
    }

    private static async Task<IResult> CallbackAsync(
        HttpRequest request,
        HttpResponse response,
        CompleteMetaBusinessConnectHandler handler,
        IOptions<MetaAppOptions> options,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (!IsMetaAppConfigured(options.Value))
            return Results.Redirect(Return("unconfigured"));

        if (!TenantIntegrationAdminEndpoints.TryGetTenantId(request.HttpContext.User, out var tenantId))
            return Results.Redirect(Return("error", "session"));

        var expectedState = request.Cookies[StateCookie];
        response.Cookies.Delete(StateCookie, new CookieOptions { Path = BasePath });

        var code = request.Query["code"].ToString();
        var state = request.Query["state"].ToString();

        if (!string.IsNullOrEmpty(request.Query["error"].ToString()))
            return Results.Redirect(Return("error", "declined"));

        if (string.IsNullOrWhiteSpace(code)
            || string.IsNullOrWhiteSpace(expectedState)
            || !string.Equals(expectedState, state, StringComparison.Ordinal))
        {
            return Results.Redirect(Return("error", "session"));
        }

        try
        {
            await handler.HandleAsync(new CompleteMetaBusinessConnectCommand(tenantId, code, CallbackUri(request, configuration)), cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            // The key is the domain's own refusal code, never a token, a code or a secret (#5374).
            loggerFactory.CreateLogger("FlowOS.Messenger.MetaBusinessConnect")
                .LogWarning("Meta business connect refused: {RefusalKey}", ex.Message);

            return Results.Redirect(Return("error", ReasonFor(ex.Message)));
        }

        return Results.Redirect(Return("connected"));
    }

    // The three «Сторінок не знайдено» causes map onto the boards IntegrationsMetaNoPagesChoice / Role / Unread; every other refusal
    // (the exchange or the Pages read rejected) is `refused`.
    internal static string ReasonFor(string refusalKey) => refusalKey switch
    {
        CompleteMessengerPageConnectHandler.NoPagesPermissionNotGranted => "choice",
        CompleteMessengerPageConnectHandler.NoPagesNoDirectRole => "role",
        CompleteMessengerPageConnectHandler.NoPagesAvailable => "unread",
        _ => "refused",
    };

    private static string Return(string outcome, string? reason = null)
        => reason is null ? $"{ReturnPath}&meta={outcome}" : $"{ReturnPath}&meta={outcome}&reason={reason}";

    // Both halves (#3970): the dialog carries the App ID, the exchange is signed with the App Secret.
    private static bool IsMetaAppConfigured(MetaAppOptions options)
        => !string.IsNullOrWhiteSpace(options.AppId) && !string.IsNullOrWhiteSpace(options.AppSecret);

    private static string CallbackUri(HttpRequest request, IConfiguration configuration)
    {
        var configuredBase = configuration["Meta:OAuthRedirectBaseUrl"];
        var baseUrl = string.IsNullOrWhiteSpace(configuredBase)
            ? $"{request.Scheme}://{request.Host}"
            : configuredBase.TrimEnd('/');

        return $"{baseUrl}{BasePath}/callback";
    }
}
