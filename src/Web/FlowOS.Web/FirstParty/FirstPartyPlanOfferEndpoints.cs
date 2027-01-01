// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Memberships;

namespace FlowOS.Web.FirstParty;

// Buying a plan of a space in the shell (#14003). The buyer is the token's, and a purchase of anybody else is never read. A card is paid on the site's page.
internal static class FirstPartyPlanOfferEndpoints
{
    private const string Route = "/api/me/studios/{slug}/plans/{planId:guid}";

    public static void Map(WebApplication app)
    {
        app.MapGet(Route, ReadAsync).AllowAnonymous();
        app.MapPost(Route + "/purchase", BuyAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        string slug, Guid planId, HttpContext http, ResolveFirstPartyCallerHandler callers, IPlanOfferClient offers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Answer(await offers.GetAsync(caller.ActorId, slug, planId, http.RequestAborted));
    }

    private static async Task<IResult> BuyAsync(
        string slug, Guid planId, HttpContext http, ResolveFirstPartyCallerHandler callers, IPlanOfferClient offers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        try
        {
            return Answer(await offers.BuyAtTheSpaceAsync(caller.ActorId, slug, planId, http.RequestAborted));
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    private static IResult Answer(PlanOfferDto? offer) =>
        offer is null ? FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound) : Results.Json(offer, FirstPartyJson.Options);
}
