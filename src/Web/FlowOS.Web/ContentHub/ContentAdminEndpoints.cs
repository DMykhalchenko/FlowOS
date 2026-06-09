using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.ContentHub;

internal static class ContentAdminEndpoints
{
    internal static IEndpointRouteBuilder MapContentAdminEndpoints(this IEndpointRouteBuilder app)
    {
        // /api/* prefix avoids colliding with the Blazor @page "/admin/content" route (#790).
        var group = app.MapGroup("/api/admin/content");

        group.MapGet("/", async (
            [FromQuery] string? status,
            [FromQuery] int page,
            [FromQuery] int pageSize,
            ClaimsPrincipal user,
            GetTenantContentPagesQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            ContentPageStatus? statusFilter = Enum.TryParse<ContentPageStatus>(status, ignoreCase: true, out var parsed)
                ? parsed
                : null;

            var pages = await handler.HandleAsync(
                new GetTenantContentPagesQuery(
                    tenantId,
                    statusFilter,
                    PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)),
                ct);
            return Results.Ok(pages);
        }).RequireAuthorization();

        group.MapGet("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            GetContentPageQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(new GetContentPageQuery(tenantId, new ContentPageId(id)), ct);
            return dto is null ? Results.NotFound() : Results.Ok(dto);
        }).RequireAuthorization();

        group.MapPost("/", async (
            [FromBody] CreateContentPageRequest request,
            ClaimsPrincipal user,
            CreateContentPageHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(
                new CreateContentPageCommand(tenantId, request.Slug, request.Title, request.Body, request.Format), ct);
            return Results.Created($"/admin/content/{dto.Id}", dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPut("/{id:guid}", async (
            Guid id,
            [FromBody] UpdateContentPageRequest request,
            ClaimsPrincipal user,
            UpdateContentPageHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(
                new UpdateContentPageCommand(
                    tenantId, new ContentPageId(id), request.Title, request.Body, request.Format,
                    request.MetaTitle, request.MetaDescription, request.OgImageUrl),
                ct);
            return Results.Ok(dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPut("/{id:guid}/slug", async (
            Guid id,
            [FromBody] ChangeSlugRequest request,
            ClaimsPrincipal user,
            ChangeContentPageSlugHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(
                new ChangeContentPageSlugCommand(tenantId, new ContentPageId(id), request.Slug), ct);
            return Results.Ok(dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPost("/{id:guid}/publish", async (
            Guid id,
            ClaimsPrincipal user,
            PublishContentPageHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(new PublishContentPageCommand(tenantId, new ContentPageId(id)), ct);
            return Results.Ok(dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPost("/{id:guid}/unpublish", async (
            Guid id,
            ClaimsPrincipal user,
            UnpublishContentPageHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(new UnpublishContentPageCommand(tenantId, new ContentPageId(id)), ct);
            return Results.Ok(dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPost("/{id:guid}/archive", async (
            Guid id,
            ClaimsPrincipal user,
            ArchiveContentPageHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(new ArchiveContentPageCommand(tenantId, new ContentPageId(id)), ct);
            return Results.Ok(dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        return app;
    }
}

internal sealed record CreateContentPageRequest(string Slug, string Title, string Body, ContentFormat Format);
internal sealed record UpdateContentPageRequest(
    string Title,
    string Body,
    ContentFormat Format,
    string? MetaTitle,
    string? MetaDescription,
    string? OgImageUrl);
internal sealed record ChangeSlugRequest(string Slug);
