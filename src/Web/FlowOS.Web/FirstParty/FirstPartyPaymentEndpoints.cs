// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Payments;

namespace FlowOS.Web.FirstParty;

// «Мої оплати» in the shell (#13903). The person is the token's; no route names one. A card payment and a receipt are pages of the web, so no route opens a checkout.
internal static class FirstPartyPaymentEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/payments", ListPaymentsAsync).AllowAnonymous();
        app.MapGet("/api/me/orders", ListWaitingOrdersAsync).AllowAnonymous();
        app.MapDelete("/api/me/orders/{id:guid}", CancelOrderAsync).AllowAnonymous();
    }

    private static async Task<IResult> ListPaymentsAsync(
        DateOnly? before, HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentPaymentHistoryClient payments, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Answer(await payments.GetAsync(caller.ActorId, before, http.RequestAborted));
    }

    private static async Task<IResult> ListWaitingOrdersAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentShopOrderClient orders, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Answer(await orders.GetWaitingAsync(caller.ActorId, http.RequestAborted));
    }

    // The client cancels only the caller's own order, and only while it waits: another person's answers as one that is not there to cancel.
    private static async Task<IResult> CancelOrderAsync(
        Guid id, Guid? space, HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentShopOrderClient orders, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (space is not { } spaceId)
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        return await orders.CancelAsync(caller.ActorId, spaceId, id, http.RequestAborted) is null
            ? Results.NoContent()
            : FirstPartyApiEndpoints.Refused("not_cancellable", StatusCodes.Status409Conflict);
    }

    private static IResult Answer<T>(T value) => Results.Json(value, FirstPartyJson.Options);
}
