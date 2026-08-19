// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Admin;

internal static class TenantAdminEndpoints
{
    internal static IEndpointRouteBuilder MapTenantAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/tenants")
            .RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPost("/{id:guid}/suspend", async (
            Guid id,
            [FromBody] TenantActionRequest request,
            ClaimsPrincipal user,
            SuspendTenantHandler handler,
            CancellationToken ct) =>
        {
            var actor = user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue("sub") ?? "unknown";
            await handler.HandleAsync(new SuspendTenantCommand(new TenantId(id), actor, request.Reason ?? string.Empty), ct);
            return Results.Ok(new { tenantId = id, action = "suspended" });
        });

        group.MapPost("/{id:guid}/activate", async (
            Guid id,
            ClaimsPrincipal user,
            ActivateTenantHandler handler,
            CancellationToken ct) =>
        {
            var actor = user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue("sub") ?? "unknown";
            await handler.HandleAsync(new ActivateTenantCommand(new TenantId(id), actor), ct);
            return Results.Ok(new { tenantId = id, action = "activated" });
        });

        group.MapPost("/{id:guid}/deactivate", async (
            Guid id,
            [FromBody] TenantActionRequest request,
            ClaimsPrincipal user,
            DeactivateTenantHandler handler,
            CancellationToken ct) =>
        {
            var actor = user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue("sub") ?? "unknown";
            await handler.HandleAsync(new DeactivateTenantCommand(new TenantId(id), actor, request.Reason ?? string.Empty), ct);
            return Results.Ok(new { tenantId = id, action = "deactivated" });
        });

        return app;
    }
}

internal sealed record TenantActionRequest(string? Reason);
