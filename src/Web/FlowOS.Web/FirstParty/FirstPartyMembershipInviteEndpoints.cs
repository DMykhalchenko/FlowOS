// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Memberships;
using FlowOS.Web.Security;

namespace FlowOS.Web.FirstParty;

// Joining a shared membership in the shell (#14072), for the person of the token. The code lets in whoever holds it: the segment is named `m`, as on the site, so that SecretPathRedactionEnricher masks what follows it.
internal static class FirstPartyMembershipInviteEndpoints
{
    private const string Route = "/api/me/m/{code}";

    public static void Map(WebApplication app)
    {
        app.MapGet(Route, ReadAsync).AllowAnonymous();
        app.MapPost(Route + "/joining", JoinAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        string code, HttpContext http, ResolveFirstPartyCallerHandler callers, IMembershipInviteClient invites, IReleaseFlagGate flags, GiftLinkRateLimiter links, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return Spent(http, links) ?? Answer(flags.IsEnabled(ReleaseFlags.MembershipsShared) ? await invites.ReadAsync(code, caller.ActorId, http.RequestAborted) : MembershipInviteSheet.Unknown);
    }

    private static async Task<IResult> JoinAsync(
        string code, HttpContext http, ResolveFirstPartyCallerHandler callers, IMembershipInviteClient invites, IReleaseFlagGate flags, GiftLinkRateLimiter links, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (Spent(http, links) is { } spent)
            return spent;
        if (!flags.IsEnabled(ReleaseFlags.MembershipsShared))
            return Answer(MembershipInviteSheet.Unknown);

        try
        {
            // Not the request's token: a phone that lost the connection must not stop the joining half way.
            return Answer(await invites.AcceptAsync(code, caller.ActorId, CancellationToken.None));
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    // One count with the page of the site and with the gifts: a press says whether a code exists as well as a look does.
    private static IResult? Spent(HttpContext http, GiftLinkRateLimiter links) =>
        links.TryAcquireLookup(SecurityExtensions.ResolveClientIp(http)) ? null : FirstPartyApiEndpoints.Refused(GiftLookupsSpent.Error, StatusCodes.Status429TooManyRequests);

    private static IResult Answer(MembershipInviteSheet sheet) =>
        sheet.State == MembershipInviteState.Unknown ? FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound) : Results.Json(sheet, FirstPartyJson.Options);
}
