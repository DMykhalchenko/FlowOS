// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

// #9373 (DEC-396 item 7) — where the payment provider sends the guest back. The key in the URL is one-time and opens nothing by
// itself: this endpoint trades it for a redirect to the guest's own personal link, and a spent, expired or unknown key goes to
// the same «open the link from the SMS» page a dead link always did.
internal static class BookingReturnEndpoints
{
    internal const string Route = "/b/return/{key}";

    // Not a real token (those are 43 characters), so the personal-link page answers it with LinkExpired.
    internal const string ExpiredTarget = "/b/expired";

    internal static IEndpointRouteBuilder MapBookingReturnEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Route, HandleAsync).AllowAnonymous();
        return endpoints;
    }

    private static async Task<IResult> HandleAsync(string key, IBookingPersonalLinkClient links, HttpContext http, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["Referrer-Policy"] = "no-referrer";
        var token = await links.ExchangeReturnKeyAsync(key, cancellationToken);
        return Results.Redirect(token is null ? ExpiredTarget : $"/b/{Uri.EscapeDataString(token)}");
    }
}
