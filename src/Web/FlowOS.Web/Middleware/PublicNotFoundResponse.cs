// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using FlowOS.Web.Components;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Middleware;

/// <summary>
/// The one not-found answer of the public surface: status 404 and its body written from outside Blazor's
/// render pipeline (which discards a body set alongside a non-2xx status), marked <c>noindex</c> in the
/// header and the document. Shared by <see cref="PublicSurfaceExistenceMiddleware"/> (a slug that names
/// nothing) and the status-code branch in Program.cs (a route that matches nothing) — so the two cannot
/// drift into answering a crawler differently (#9973).
/// </summary>
internal static class PublicNotFoundResponse
{
    internal static async Task WriteAsync(HttpContext context, IStringLocalizer<PublicResource> localizer)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentType = "text/html; charset=utf-8";
        // TryAdd: a stricter value set earlier in the pipeline (the phone-slug profile's «noindex, nofollow», #9974) stays.
        context.Response.Headers.TryAdd("X-Robots-Tag", "noindex");
        await context.Response.WriteAsync(Render(localizer, ThemeCookie.Resolve(context)), context.RequestAborted).ConfigureAwait(false);
    }

    private static string Render(IStringLocalizer<PublicResource> localizer, string theme)
    {
        var title = WebUtility.HtmlEncode(localizer["PublicNotFound.PageTitle"].Value);
        var body = WebUtility.HtmlEncode(localizer["PublicNotFound.Body"].Value);
        var backHome = WebUtility.HtmlEncode(localizer["PublicNotFound.BackHome"].Value);
        var themeVersion = AssetVersion.Of("css/radzen-theme.css");
        var appVersion = AssetVersion.Of("css/app.css");
        var scriptVersion = AssetVersion.OfScript("theme");
        var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

        return $$"""
            <!doctype html>
            <html lang="{{language}}" data-theme="{{theme}}">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <meta name="robots" content="noindex" />
              <title>{{title}}</title>
              <link rel="stylesheet" href="/css/radzen-theme.css?v={{themeVersion}}" />
              <link rel="stylesheet" href="/css/app.css?v={{appVersion}}" />
              <style>
                .public-404 {
                  min-height: 100dvh;
                  display: flex;
                  flex-direction: column;
                  align-items: center;
                  justify-content: center;
                  gap: 1rem;
                  padding: 2rem;
                  text-align: center;
                  color: var(--sumi);
                  background: var(--paper);
                }
                .public-404 a { color: inherit; }
              </style>
            </head>
            <body>
              <div class="public-404">
                <p>{{body}}</p>
                <a href="/">{{backHome}}</a>
              </div>
              <script src="/js/theme.js?v={{scriptVersion}}"></script>
            </body>
            </html>
            """;
    }
}
