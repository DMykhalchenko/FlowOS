// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.LearningPaths;

internal static class LearningPathAdminEndpoints
{
    internal static IEndpointRouteBuilder MapLearningPathAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/learning-paths");

        group.MapGet("/", async (
            [FromQuery] string? status,
            [FromQuery] int page,
            [FromQuery] int pageSize,
            ClaimsPrincipal user,
            GetTenantLearningPathsQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            LearningPathStatus? statusFilter = Enum.TryParse<LearningPathStatus>(status, ignoreCase: true, out var parsed)
                ? parsed
                : null;

            var paths = await handler.HandleAsync(
                new GetTenantLearningPathsQuery(
                    tenantId, statusFilter,
                    PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)),
                ct);
            return Results.Ok(paths);
        }).RequireAuthorization();

        group.MapPost("/", async (
            [FromBody] CreateLearningPathRequest request,
            ClaimsPrincipal user,
            CreateLearningPathHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(new CreateLearningPathCommand(tenantId, request.Slug, request.Title), ct);
            return Results.Created($"/admin/learning-paths/{dto.Id}", dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPost("/{id:guid}/steps", async (
            Guid id,
            [FromBody] AddStepRequest request,
            ClaimsPrincipal user,
            AddStepHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(
                new AddStepCommand(tenantId, new LearningPathId(id),
                    request.Title, request.ContentPageId, request.ClassTypeId, request.IsRequired), ct);
            return Results.Ok(dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPut("/{id:guid}/steps/order", async (
            Guid id,
            [FromBody] ReorderStepsRequest request,
            ClaimsPrincipal user,
            ReorderStepsHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(
                new ReorderStepsCommand(tenantId, new LearningPathId(id), request.OrderedStepIds), ct);
            return Results.Ok(dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapDelete("/{id:guid}/steps/{stepId:guid}", async (
            Guid id, Guid stepId,
            ClaimsPrincipal user,
            RemoveStepHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(
                new RemoveStepCommand(tenantId, new LearningPathId(id), new StepId(stepId)), ct);
            return Results.Ok(dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPost("/{id:guid}/publish", async (
            Guid id, ClaimsPrincipal user, PublishLearningPathHandler handler, CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(new PublishLearningPathCommand(tenantId, new LearningPathId(id)), ct);
            return Results.Ok(dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPost("/{id:guid}/unpublish", async (
            Guid id, ClaimsPrincipal user, UnpublishLearningPathHandler handler, CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(new UnpublishLearningPathCommand(tenantId, new LearningPathId(id)), ct);
            return Results.Ok(dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPost("/{id:guid}/archive", async (
            Guid id, ClaimsPrincipal user, ArchiveLearningPathHandler handler, CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(new ArchiveLearningPathCommand(tenantId, new LearningPathId(id)), ct);
            return Results.Ok(dto);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        return app;
    }
}

internal sealed record CreateLearningPathRequest(string Slug, string Title);
internal sealed record AddStepRequest(string Title, Guid? ContentPageId, Guid? ClassTypeId, bool IsRequired);
internal sealed record ReorderStepsRequest(IReadOnlyList<Guid> OrderedStepIds);
