// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Web;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Infrastructure;
using FlowOS.Web.Components;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Messenger;

// Meta v2 L1 (#10243, meta-integration-v2.md §3.5) — a teacher confirms their own Instagram through Instagram Login (no Facebook Page).
// The person-level twin of MetaBusinessConnectEndpoints, shaped like PractitionerGoogleCalendarConnectEndpoints: plain authentication plus
// the platform_actor_id claim (the connection is IPlatformOwned — it belongs to the person, never to a space), a state cookie, and an
// unconfigured deployment refused in-app (#3970). Returns to the teacher's «Викладання» settings, where the «Instagram» sheet reads
// `instagram=` and `reason=`.
internal static class PractitionerInstagramConnectEndpoints
{
    private const string BasePath = "/connect/instagram";
    private const string StateCookie = "fw_pract_instagram_oauth_state";
    private const string ReturnPath = "/settings?place=teach";

    // instagram_business_basic is the whole of L1: the account's id and @username. Messages and publishing are later layers, with their own consent.
    internal const string Scope = "instagram_business_basic";

    internal static IEndpointRouteBuilder MapPractitionerInstagramConnectEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(BasePath).RequireAuthorization();

        group.MapGet("/start", Start);
        group.MapGet("/callback", CallbackAsync);

        return endpoints;
    }

    private static IResult Start(HttpRequest request, HttpResponse response, IOptions<MetaAppOptions> options, IConfiguration configuration)
    {
        if (!TryGetActorId(request.HttpContext.User, out _))
            return Results.Forbid();

        if (!options.Value.IsInstagramLoginConfigured)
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

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["client_id"] = options.Value.InstagramAppId;
        query["redirect_uri"] = CallbackUri(request, configuration);
        query["response_type"] = "code";
        query["scope"] = Scope;
        query["state"] = state;

        return Results.Redirect($"{options.Value.InstagramAuthorizeUrl}?{query}");
    }

    private static async Task<IResult> CallbackAsync(
        HttpRequest request,
        HttpResponse response,
        CompletePractitionerInstagramConnectHandler handler,
        IOptions<MetaAppOptions> options,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(request.HttpContext.User, out var actorId))
            return Results.Forbid();

        if (!options.Value.IsInstagramLoginConfigured)
            return Results.Redirect(Return("unconfigured"));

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
            await handler.HandleAsync(new CompletePractitionerInstagramConnectCommand(actorId, code, CallbackUri(request, configuration)), cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            // The domain's refusal key only — never a token or a code (#5374).
            loggerFactory.CreateLogger("FlowOS.Messenger.PractitionerInstagramConnect")
                .LogWarning("Practitioner Instagram connect refused: {RefusalKey}", ex.Message);

            return Results.Redirect(Return("error", ReasonFor(ex.Message)));
        }

        return Results.Redirect(Return("connected"));
    }

    internal static string ReasonFor(string refusalKey) => refusalKey switch
    {
        CompletePractitionerInstagramConnectHandler.AccountTaken => "taken",
        _ => "refused",
    };

    private static string Return(string outcome, string? reason = null)
        => reason is null ? $"{ReturnPath}&instagram={outcome}" : $"{ReturnPath}&instagram={outcome}&reason={reason}";

    // Same base as the space's Meta door: one Meta:OAuthRedirectBaseUrl for every Meta callback of a deployment.
    private static string CallbackUri(HttpRequest request, IConfiguration configuration)
    {
        var configuredBase = configuration["Meta:OAuthRedirectBaseUrl"];
        var baseUrl = string.IsNullOrWhiteSpace(configuredBase)
            ? $"{request.Scheme}://{request.Host}"
            : configuredBase.TrimEnd('/');

        return $"{baseUrl}{BasePath}/callback";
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
