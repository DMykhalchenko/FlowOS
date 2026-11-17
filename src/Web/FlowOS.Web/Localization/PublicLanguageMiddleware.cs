// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Http.Extensions;

namespace FlowOS.Web.Localization;

/// <summary>
/// DEC-412 items 1–4: <c>/en/…</c> is the same application under a path base. The prefix moves from <c>Path</c> to <c>PathBase</c> — before routing — so the router, the static files,
/// the Blazor circuit and every relative URL of the page (the <c>&lt;base href&gt;</c> follows the path base) work under <c>/en/</c> without a second set of routes. A <em>page</em> that has no
/// English version answers 301 to its root path, with the query. The language is stated on the request for the culture provider: English on a path under <c>/en/</c>, Ukrainian on a root
/// path that has an English version, nothing elsewhere (the signed-in application, spaces, teachers and guides keep their own order: user setting, cookie, <c>uk</c>).
/// </summary>
/// <remarks>Must run before <c>UseRouting</c> — the endpoint is chosen on the path it sees.</remarks>
internal sealed class PublicLanguageMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (PublicLanguage.TryStripEnglishPrefix(request.Path.Value ?? "/", out var rootPath))
        {
            if (PublicLanguage.IsPageLike(rootPath) && !PublicLanguage.HasEnglish(rootPath))
            {
                context.Response.StatusCode = StatusCodes.Status301MovedPermanently;
                context.Response.Headers.Location = request.PathBase + rootPath + request.QueryString;
                return Task.CompletedTask;
            }

            request.PathBase += PublicLanguage.EnglishPrefix;
            request.Path = rootPath;
            context.Items[PublicLanguage.ItemKey] = PublicLanguage.English;
        }
        else if (PublicLanguage.IsPageLike(request.Path.Value ?? "/") && PublicLanguage.HasEnglish(request.Path.Value ?? "/"))
        {
            context.Items[PublicLanguage.ItemKey] = PublicLanguage.Ukrainian;
        }

        return next(context);
    }
}
