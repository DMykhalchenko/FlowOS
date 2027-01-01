// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Public;
using FlowOS.Web.Shop;

namespace FlowOS.Web.FirstParty;

// The public shop of a space in the shell (#14019): the shelf anybody sees, and an order for pick-up by the token's person. A guest orders on the site.
internal static class FirstPartyShopEndpoints
{
    private const string Route = "/api/me/studios/{slug}/shop";

    public static void Map(WebApplication app)
    {
        app.MapGet(Route, ReadAsync).AllowAnonymous();
        app.MapGet(Route + "/terms", ReadTermsAsync).AllowAnonymous();
        app.MapPut(Route + "/orders/{orderId:guid}", OrderAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, ISpaceShopReader shops, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await shops.ReadAsync(slug, caller.ActorId, http.RequestAborted) is { } shop ? Results.Json(shop, FirstPartyJson.Options) : Absent();
    }

    private static async Task<IResult> ReadTermsAsync(
        string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, PublicSpaceGate gate, IPublicShopOrderClient orders, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await gate.FindAsync(slug, caller.ActorId, http.RequestAborted) is not null
            && await orders.GetTermsAsync(slug, caller.ActorId, http.RequestAborted) is { } terms ? Results.Json(terms, FirstPartyJson.Options) : Absent();
    }

    // The sheet names the order before it sends it, so the same press sent twice is one order.
    private static async Task<IResult> OrderAsync(
        string slug, Guid orderId, HttpContext http, ResolveFirstPartyCallerHandler callers, PublicSpaceGate gate, IPublicShopOrderClient orders, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (orderId == Guid.Empty || await FirstPartyApiEndpoints.BodyAsync<OrderRequest>(http) is not { ProductId: { } product, Quantity: > 0 and var quantity, ShownPriceKopecks: { } price })
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);
        if (await gate.FindAsync(slug, caller.ActorId, http.RequestAborted) is null)
            return Absent();

        var result = await orders.PlaceAsPersonAsync(new ShopOrderChoice(slug, product, quantity, price, orderId), caller.ActorId, http.RequestAborted);
        return result switch
        {
            { Placed: not null } => Results.Json(result, FirstPartyJson.Options),
            { Refusal: PublicShopOrderClient.Unexpected } => FirstPartyApiEndpoints.Refused("unexpected", StatusCodes.Status500InternalServerError),
            // The product as it stands now goes with the refusal: the sheet is redrawn from it.
            _ => Results.Json(result with { Current = result.Current is { } now ? SpaceShopReader.AsABuyerSees(now) : null }, FirstPartyJson.Options, statusCode: StatusCodes.Status409Conflict),
        };
    }

    private static IResult Absent() => FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound);

    private sealed record OrderRequest(Guid? ProductId, int? Quantity, long? ShownPriceKopecks);
}
