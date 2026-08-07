using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Middleware;

// #3719 — the public storefront/profile/content-page surface answered HTTP 200 for a slug that does not
// exist: each page's own not-found query ran correctly and rendered the right body, but the status line
// said otherwise. The first two fixes tried both failed against a live server, not a test:
//   1. Each page set `HttpContext.Response.StatusCode = 404` itself, from inside its own render — status
//      landed, but got rewritten to a 302 → /error/404 → 200 by the status-code-pages redirect branch.
//   2. Excluding these routes from that branch and setting the status BEFORE Blazor's router even ran
//      (in this middleware, calling `_next` normally afterward) — no redirect, but the real response
//      still came back `404` with `Content-Length: 0`. Measured live (curl) on this exact branch: setting
//      a non-2xx status ahead of an InteractiveServer render (App.razor + Program.cs's
//      AddInteractiveServerRenderMode are global) makes ASP.NET Core discard the component's rendered
//      body regardless of WHEN the status was set — a framework behaviour, not a timing bug in either
//      attempt.
// So this is the third, and it is the one Yoda's review asked for directly: resolve "does this slug
// exist" and, if not, write BOTH the status and the body from this one layer — never handing the
// not-found response to Blazor's render pipeline at all. One shared body across all four routes (the
// one-message rule already required this to be indistinguishable by REASON; it is now also
// indistinguishable by SURFACE) instead of four page-specific `sh-not-found`/`NotFound` blocks, because
// those blocks were exactly what the interactive render pipeline would not deliver.
internal sealed class PublicSurfaceExistenceMiddleware
{
    private static readonly Regex StudioClassesRoute =
        new(@"^/s/(?<slug>[^/]+)/classes/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex StudioHomeRoute =
        new(@"^/s/(?<slug>[^/]+)/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PractitionerProfileRoute =
        new(@"^/p/(?<slug>[^/]+)/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ContentPageRoute =
        new(@"^/pages/(?<tenant>[^/]+)/(?<slug>[^/]+)/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly RequestDelegate _next;

    public PublicSurfaceExistenceMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(
        HttpContext context,
        ITenantRepository tenants,
        IPractitionerProfileRepository practitioners,
        IPublicContentClient contentPages,
        IStringLocalizer<PublicResource> localizer)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        var exists = await ResolveAsync(path, tenants, practitioners, contentPages, context.RequestAborted)
            .ConfigureAwait(false);

        // null = not one of the routes this middleware governs; fall through to Blazor as normal.
        if (exists == false)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.WriteAsync(Render(localizer), context.RequestAborted).ConfigureAwait(false);
            return;
        }

        await _next(context).ConfigureAwait(false);
    }

    private static string Render(IStringLocalizer<PublicResource> localizer)
    {
        var title = WebUtility.HtmlEncode(localizer["PublicNotFound.PageTitle"].Value);
        var body = WebUtility.HtmlEncode(localizer["PublicNotFound.Body"].Value);
        var backHome = WebUtility.HtmlEncode(localizer["PublicNotFound.BackHome"].Value);
        var v = AssetVersion.Current;

        return $$"""
            <!doctype html>
            <html>
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <meta name="robots" content="noindex" />
              <title>{{title}}</title>
              <link rel="stylesheet" href="/css/radzen-theme.css?v={{v}}" />
              <link rel="stylesheet" href="/css/app.css?v={{v}}" />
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
                  color: var(--sumi, #2a2620);
                  background: var(--paper, #e8ddc8);
                }
                .public-404 a { color: inherit; }
              </style>
            </head>
            <body>
              <div class="public-404">
                <p>{{body}}</p>
                <a href="/">{{backHome}}</a>
              </div>
            </body>
            </html>
            """;
    }

    private static async Task<bool?> ResolveAsync(
        string path,
        ITenantRepository tenants,
        IPractitionerProfileRepository practitioners,
        IPublicContentClient contentPages,
        CancellationToken cancellationToken)
    {
        var studioMatch = StudioClassesRoute.Match(path) is { Success: true } classes ? classes : StudioHomeRoute.Match(path);
        if (studioMatch.Success)
        {
            var tenant = await tenants.FindBySlugAsync(studioMatch.Groups["slug"].Value, cancellationToken)
                .ConfigureAwait(false);
            return tenant is { Status: TenantStatus.Active };
        }

        var practitionerMatch = PractitionerProfileRoute.Match(path);
        if (practitionerMatch.Success)
        {
            var profile = await practitioners.FindBySlugAsync(practitionerMatch.Groups["slug"].Value, cancellationToken)
                .ConfigureAwait(false);
            return profile is { Status: PractitionerStatus.Active };
        }

        var pageMatch = ContentPageRoute.Match(path);
        if (pageMatch.Success)
        {
            var page = await contentPages.GetPublishedPageBySlugAsync(
                pageMatch.Groups["tenant"].Value, pageMatch.Groups["slug"].Value, cancellationToken).ConfigureAwait(false);
            return page is not null;
        }

        return null;
    }
}
