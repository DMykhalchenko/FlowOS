// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Memberships;

namespace FlowOS.Web.FirstParty;

// Buying a plan of a space in the shell (#14003). The buyer is the token's, and a purchase of anybody else is never read. A card is taken on the provider's page.
internal static class FirstPartyPlanOfferEndpoints
{
    private const string Route = "/api/me/studios/{slug}/plans/{planId:guid}";

    public static void Map(WebApplication app)
    {
        app.MapGet(Route, ReadAsync).AllowAnonymous();
        app.MapPost(Route + "/purchase", BuyAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost(Route + "/card", PayByCardAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost(Route + "/gift", BuyGiftAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet(Route + "/gift/{purchaseId:guid}", ReadGiftAsync).AllowAnonymous();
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

    // #14114 — the address the card is taken at is answered, never followed here.
    private static async Task<IResult> PayByCardAsync(
        string slug, Guid planId, HttpContext http, ResolveFirstPartyCallerHandler callers, IPlanOfferClient offers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        try
        {
            return Answer(await offers.PayByCardAsync(caller.ActorId, slug, planId, http.RequestAborted));
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    // #14033 — the words travel in the body and the code only in the answer, so neither is in an address that a log keeps.
    private static async Task<IResult> BuyGiftAsync(
        string slug, Guid planId, HttpContext http, ResolveFirstPartyCallerHandler callers, IPlanOfferClient offers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        if (await FirstPartyApiEndpoints.BodyAsync<PlanGiftRequest>(http) is not { } gift)
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        try
        {
            return Answer(await offers.BuyAsGiftAsync(caller.ActorId, slug, planId, gift.RecipientName ?? string.Empty, gift.Wish, http.RequestAborted));
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    private static async Task<IResult> ReadGiftAsync(
        string slug, Guid planId, Guid purchaseId, HttpContext http, ResolveFirstPartyCallerHandler callers, IPlanOfferClient offers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Answer(await offers.GetGiftAsync(caller.ActorId, slug, planId, purchaseId, http.RequestAborted));
    }

    private static IResult Answer<T>(T? offer)
        where T : class =>
        offer is null ? FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound) : Results.Json(offer, FirstPartyJson.Options);
}
