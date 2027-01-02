// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.Account;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Relationships;
using FlowOS.Web.Security;

namespace FlowOS.Web.FirstParty;

// Accepting an invitation in the shell (#14077), for the person of the access token. The invitation's token lets in whoever holds it: the segment is named `invite`, as on the site, so that SecretPathRedactionEnricher masks what follows it.
internal static class FirstPartyInvitationEndpoints
{
    private const string Route = "/api/me/invite/{token}";

    public static void Map(WebApplication app)
    {
        app.MapGet(Route, ReadAsync).AllowAnonymous();
        app.MapPost(Route + "/acceptance", AcceptAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        string token, HttpContext http, ResolveFirstPartyCallerHandler callers, IInvitationClient invitations, TeacherInvitationRateLimiter links, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return Spent(http, links) ?? Answer(await invitations.ReadAsync(token, http.RequestAborted));
    }

    private static async Task<IResult> AcceptAsync(
        string token, HttpContext http, ResolveFirstPartyCallerHandler callers, IInvitationClient invitations, TeacherInvitationRateLimiter links, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (Spent(http, links) is { } spent)
            return spent;

        try
        {
            // Not the request's token: a phone that lost the connection must not stop the acceptance half way.
            return Answer(await invitations.AcceptAsync(token, caller.ActorId, CancellationToken.None));
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    // One count with the page of the site (#6663): a press says whether a link exists as well as a look does.
    private static IResult? Spent(HttpContext http, TeacherInvitationRateLimiter links) =>
        links.TryAcquireLookup(SecurityExtensions.ResolveClientIp(http)) ? null : FirstPartyApiEndpoints.Refused(InvitationLookupsSpent.Error, StatusCodes.Status429TooManyRequests);

    private static IResult Answer(InvitationLanding landing) =>
        landing.State == InvitationState.Unknown ? FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound) : Results.Json(landing, FirstPartyJson.Options);
}
