// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Errors;

namespace FlowOS.Web.Middleware;

// D32-E4 / D32-K-E4 (#7529) — a 500 is turned into a redirect to /error/500 by StatusCodePages, and a redirect drops
// everything about the request that failed. This runs INSIDE that redirect and, on the way out, leaves two short
// cookies for the error page to read: the request's correlation id (the code shown to the person) and the path to
// retry. Both live five minutes, only on /error, HttpOnly — the page reads them on the server; script never does.
//
// It does not catch anything: an exception nobody handles still ends as the server's blank 500, as before. This only
// labels the 500s the pipeline already produces.
internal sealed class ServerErrorReferenceMiddleware
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly RequestDelegate _next;

    public ServerErrorReferenceMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        await _next(context);

        if (context.Response.StatusCode != StatusCodes.Status500InternalServerError || context.Response.HasStarted)
            return;

        if (context.Items[CorrelationIdMiddleware.HttpContextKey] is not string id || !ErrorReference.IsValid(id))
            return;

        var options = new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            MaxAge = Lifetime,
            Path = "/error",
        };
        context.Response.Cookies.Append(ErrorReference.CookieName, id, options);

        if (ErrorReference.LocalReturnPath(context.Request.Path + context.Request.QueryString) is { } from)
            context.Response.Cookies.Append(ErrorReference.FromCookieName, from, options);
    }
}
