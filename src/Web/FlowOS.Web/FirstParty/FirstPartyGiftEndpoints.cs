// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Memberships;
using FlowOS.Web.Security;

namespace FlowOS.Web.FirstParty;

// Activating a gift in the shell (#14024), for the person of the token. The code opens the gift for whoever holds it: the segment is named `gift` so that SecretPathRedactionEnricher masks what follows it.
internal static class FirstPartyGiftEndpoints
{
    private const string Route = "/api/me/gift/{code}";

    public static void Map(WebApplication app)
    {
        app.MapGet(Route, ReadAsync).AllowAnonymous();
        app.MapPost(Route + "/activation", ActivateAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        string code, HttpContext http, ResolveFirstPartyCallerHandler callers, IGiftRedemptionClient gifts, GiftLinkRateLimiter links, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return Spent(http, links) ?? Answer(await gifts.ReadAsync(code, caller.ActorId, http.RequestAborted));
    }

    private static async Task<IResult> ActivateAsync(
        string code, HttpContext http, ResolveFirstPartyCallerHandler callers, IGiftRedemptionClient gifts, GiftLinkRateLimiter links, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (Spent(http, links) is { } spent)
            return spent;

        try
        {
            // Not the request's token: a phone that lost the connection must not stop the activation half way.
            return Answer(await gifts.ActivateAsync(code, caller.ActorId, CancellationToken.None));
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    // One count with the page of the site: a press says whether a code exists as well as a look does.
    private static IResult? Spent(HttpContext http, GiftLinkRateLimiter links) =>
        links.TryAcquireLookup(SecurityExtensions.ResolveClientIp(http)) ? null : FirstPartyApiEndpoints.Refused(GiftLookupsSpent.Error, StatusCodes.Status429TooManyRequests);

    private static IResult Answer(GiftSheet sheet) =>
        sheet.Gift is null ? FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound) : Results.Json(sheet, FirstPartyJson.Options);
}
