// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace FlowOS.Web.FirstParty;

// ADR-0032 §1-5 / #11867: sign-in for the native shell. A public client: the person signs in on the web pages as usual, the system browser is sent
// back to the shell's https app link with a one-use code, and the shell trades it (with the PKCE verifier) for tokens. Which client and which address
// are allowed is configuration (FirstPartyAuth:Clients); with none configured every call is refused.
public static class FirstPartyAuthEndpoints
{
    public static WebApplication MapFirstPartyAuthEndpoints(this WebApplication app)
    {
        app.MapGet("/connect/authorize", AuthorizeAsync).AllowAnonymous();
        app.MapPost("/connect/token", IssueTokenAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/connect/revoke", RevokeAsync).AllowAnonymous().DisableAntiforgery();
        return app;
    }

    private static async Task<IResult> AuthorizeAsync(
        HttpContext http, AuthorizeFirstPartyHandler handler, IFirstPartyClientRegistry clients, SignInManager<FlowOSUser> signInManager, PublicApiLimits limits)
    {
        if (!limits.TakeForAddress(SecurityExtensions.ResolveClientIp(http), 1))
            return Refused("rate_limited", StatusCodes.Status429TooManyRequests);

        var query = http.Request.Query;
        http.Response.Headers.CacheControl = "no-store";

        // The person signed out in the app (#14112): this browser may still remember them, so its session ends and the sign-in page asks. The address it returns to carries no
        // prompt, or it would ask for ever. Only for a registered client and its address, as for a code; both are public, so a link of another page can end a session too, but it gives nobody access.
        if (query["prompt"] == "login")
        {
            if (!clients.IsRegistered(query["client_id"].ToString(), query["redirect_uri"].ToString()))
                return Refused("invalid_request", StatusCodes.Status400BadRequest);

            await signInManager.SignOutAsync();
            var again = http.Request.Path + QueryString.Create(query.Where(p => p.Key != "prompt"));
            return Results.Redirect(QueryHelpers.AddQueryString("/account/sign-in", "returnUrl", again));
        }

        if (http.User.Identity?.IsAuthenticated != true)
            return Results.Challenge();

        if (query["response_type"] != "code" || query["code_challenge_method"] != "S256"
            || !Guid.TryParse(
                (http.User.FindFirst(FlowClaimTypes.PlatformActorId) ?? http.User.FindFirst(ClaimTypes.NameIdentifier))?.Value, out var actor))
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        var redirect = query["redirect_uri"].ToString();
        var code = await handler.AuthorizeAsync(
            new PlatformActorId(actor), query["client_id"].ToString(), redirect, query["code_challenge"].ToString(), http.RequestAborted);

        // A refused request is never redirected: the address was not checked, or the account may not sign in.
        if (code is null)
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        var target = QueryHelpers.AddQueryString(redirect, "code", code);
        if (query["state"].ToString() is { Length: > 0 } state)
            target = QueryHelpers.AddQueryString(target, "state", state);
        return Results.Redirect(target);
    }

    private static async Task<IResult> IssueTokenAsync(HttpContext http, IssueFirstPartyTokensHandler tokens, PublicApiLimits limits)
    {
        if (!limits.TakeForAddress(SecurityExtensions.ResolveClientIp(http), 1))
            return Refused("rate_limited", StatusCodes.Status429TooManyRequests);
        http.Response.Headers.CacheControl = "no-store";
        if (!http.Request.HasFormContentType)
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        var form = await http.Request.ReadFormAsync(http.RequestAborted);
        var clientId = form["client_id"].ToString();
        FirstPartyTokenOutcome outcome;
        switch (form["grant_type"].ToString())
        {
            case "authorization_code":
                outcome = await tokens.ExchangeCodeAsync(
                    clientId, form["code"].ToString(), form["redirect_uri"].ToString(), form["code_verifier"].ToString(),
                    form["device_id"].ToString(), form["device_label"].ToString(), http.RequestAborted);
                break;
            case "refresh_token":
                outcome = await tokens.RefreshAsync(clientId, form["refresh_token"].ToString(), http.RequestAborted);
                break;
            default:
                return Refused("unsupported_grant_type", StatusCodes.Status400BadRequest);
        }

        if (outcome.Tokens is not { } issued)
        {
            return outcome.ClientRefused
                ? Refused("invalid_client", StatusCodes.Status401Unauthorized)
                : Refused("invalid_grant", StatusCodes.Status400BadRequest);
        }

        return Results.Json(new Dictionary<string, object>
        {
            ["access_token"] = issued.AccessToken,
            ["token_type"] = "Bearer",
            ["expires_in"] = issued.ExpiresInSeconds,
            ["refresh_token"] = issued.RefreshToken,
        });
    }

    // RFC 7009: the answer is 200 whatever was found, so a caller cannot probe for live tokens.
    private static async Task<IResult> RevokeAsync(HttpContext http, RevokeFirstPartyTokenHandler revoke, PublicApiLimits limits)
    {
        if (!limits.TakeForAddress(SecurityExtensions.ResolveClientIp(http), 1))
            return Refused("rate_limited", StatusCodes.Status429TooManyRequests);
        http.Response.Headers.CacheControl = "no-store";
        if (!http.Request.HasFormContentType)
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        var form = await http.Request.ReadFormAsync(http.RequestAborted);
        return await revoke.RevokeAsync(form["client_id"].ToString(), form["token"].ToString(), http.RequestAborted)
            ? Results.Ok()
            : Refused("invalid_client", StatusCodes.Status401Unauthorized);
    }

    private static IResult Refused(string error, int status) =>
        Results.Json(new Dictionary<string, string> { ["error"] = error }, statusCode: status);
}
