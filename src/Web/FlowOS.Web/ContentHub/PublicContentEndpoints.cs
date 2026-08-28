// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Web.ContentHub;

internal static class PublicContentEndpoints
{
    internal static IEndpointRouteBuilder MapPublicContentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/public/{tenantSlug}/pages").RequireRateLimiting("anonymous");

        group.MapGet("/{slug}", async (
            string tenantSlug,
            string slug,
            ITenantRepository tenantRepo,
            GetPublishedPageBySlugQueryHandler handler,
            CancellationToken ct) =>
        {
            var tenant = await tenantRepo.FindBySlugAsync(tenantSlug, ct).ConfigureAwait(false);
            if (tenant is null) return Results.NotFound(new { error = "tenant.slug_not_found" });

            Slug pageSlug;
            try
            {
                pageSlug = Slug.Create(slug);
            }
            catch (InvalidOperationException)
            {
                return Results.NotFound();
            }

            var page = await handler.HandleAsync(new GetPublishedPageBySlugQuery(tenant.Id, pageSlug), ct);
            // #4593 — this API must not hand out an unresolved TenantFact token (e.g. the studio phone)
            // to a caller with no way to resolve it; the same resolution PublicContentClient applies for
            // the Blazor page.
            return page is null ? Results.NotFound() : Results.Ok(PublicContentClient.ResolveTenantFactCtas(page, tenant));
        });

        return app;
    }
}
