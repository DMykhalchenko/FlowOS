// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Memberships;

namespace FlowOS.Web.FirstParty;

// A teacher's plan as a gift in the shell (#14051). The buyer is the token's, and an order of anybody else is never told. The words travel in the body and the code only in the answer.
internal static class FirstPartyTeacherGiftEndpoints
{
    private const string Route = "/api/me/catalogue/teachers/{slug}/plans/{planId:guid}/gift";

    public static void Map(WebApplication app)
    {
        app.MapGet(Route, ReadAsync).AllowAnonymous();
        app.MapGet(Route + "/{orderId:guid}", ReadOrderAsync).AllowAnonymous();
        app.MapPut(Route + "/{orderId:guid}", OrderAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static Task<IResult> ReadAsync(
        string slug, Guid planId, HttpContext http, ResolveFirstPartyCallerHandler callers, ITeacherGiftOfferClient gifts, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        ToldAsync(slug, planId, order: null, http, callers, gifts, ipLimits, limits);

    private static Task<IResult> ReadOrderAsync(
        string slug, Guid planId, Guid orderId, HttpContext http, ResolveFirstPartyCallerHandler callers, ITeacherGiftOfferClient gifts, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        ToldAsync(slug, planId, orderId, http, callers, gifts, ipLimits, limits);

    private static async Task<IResult> ToldAsync(
        string slug, Guid planId, Guid? order, HttpContext http, ResolveFirstPartyCallerHandler callers, ITeacherGiftOfferClient gifts, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Answer(await gifts.GetAsync(slug, planId, caller.ActorId, order, http.RequestAborted));
    }

    private static async Task<IResult> OrderAsync(
        string slug, Guid planId, Guid orderId, HttpContext http, ResolveFirstPartyCallerHandler callers, ITeacherGiftOfferClient gifts, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (orderId == Guid.Empty || await FirstPartyApiEndpoints.BodyAsync<PlanGiftRequest>(http) is not { } words)
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        try
        {
            return Answer(await gifts.OrderAsync(slug, planId, caller.ActorId, orderId, words.RecipientName, words.Wish, http.RequestAborted));
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    private static IResult Answer<T>(T? told)
        where T : class =>
        told is null ? FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound) : Results.Json(told, FirstPartyJson.Options);
}
