// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.Consent;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.WebUtilities;

namespace FlowOS.Web.DeveloperPlatform;

// The two keys of the consent page. A form post, so that the browser can leave for the app's own address.
public static class ConsentEndpoints
{
    public const string PagePath = "/apps/consent";
    public const string DecidePath = "/apps/consent/decide";

    public static WebApplication MapConsentEndpoints(this WebApplication app)
    {
        // The token is checked here by hand: it is what ties the decision to the session that saw the page (ADR-0028).
        app.MapPost(DecidePath, DecideAsync).RequireAuthorization().DisableAntiforgery();
        return app;
    }

    private static async Task<IResult> DecideAsync(
        HttpContext http, IAntiforgery antiforgery, IReleaseFlagGate flags,
        DescribeConsentHandler describe, AllowConsentHandler allow)
    {
        if (!flags.IsEnabled(ReleaseFlags.DeveloperPlatformAppConsent))
            return Results.NotFound();
        if (!http.Request.HasFormContentType || !await antiforgery.IsRequestValidAsync(http))
            return Results.BadRequest();

        var form = await http.Request.ReadFormAsync(http.RequestAborted);
        var link = new ConsentLink(
            form["client_id"], form["redirect_uri"], form["response_type"], form["scope"], form["state"],
            form["code_challenge"], form["code_challenge_method"]);
        var raw = http.User.FindFirstValue(FlowClaimTypes.PlatformActorId) ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(raw, out var actorId) || link.ToRequest() is not { } request)
            return Back();

        var actor = new PlatformActorId(actorId);
        // Nothing is sent to an address before the request is known to be that app's own.
        if (await describe.HandleAsync(request, actor, http.RequestAborted) is null)
            return Back();

        var answer = new Dictionary<string, string?> { ["state"] = link.State };
        if (form["decision"] == "allow")
        {
            if (!Guid.TryParse(form["space"], out var space)
                || await allow.HandleAsync(request, actor, new TenantId(space), http.RequestAborted) is not { } code)
                return Back();
            answer["code"] = code;
        }
        else
        {
            answer["error"] = "access_denied";
        }

        return Results.Redirect(QueryHelpers.AddQueryString(request.RedirectUri, answer));
    }

    // Back to the page without the request: it says the link did not work.
    private static IResult Back() => Results.LocalRedirect(PagePath);
}
