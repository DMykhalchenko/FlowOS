// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Admin;

internal static class TenantAdminEndpoints
{
    internal static IEndpointRouteBuilder MapTenantAdminEndpoints(this IEndpointRouteBuilder app)
    {
        // #5960 — PlatformAdmin, not the studio Host policy: a Host runs one studio (a tenant), and these
        // handlers load the target by route id with no ownership check, so a Host could change the
        // lifecycle of ANY studio (DEC-075: Host is not a platform role).
        var group = app.MapGroup("/admin/tenants")
            .RequireAuthorization(AuthorizationPolicies.PlatformAdmin);

        group.MapPost("/{id:guid}/suspend", async (
            Guid id,
            [FromBody] TenantActionRequest request,
            HttpContext http,
            SuspendTenantHandler handler,
            CancellationToken ct) =>
        {
            if (!OperatorContextFactory.TryFrom(http, out var actor))
                return Results.BadRequest(new { error = "platform.operator_identity_missing" });

            await handler.HandleAsync(new SuspendTenantCommand(new TenantId(id), actor!, request.Reason ?? string.Empty), ct);
            return Results.Ok(new { tenantId = id, action = "suspended" });
        });

        group.MapPost("/{id:guid}/activate", async (
            Guid id,
            [FromBody] TenantActionRequest request,
            HttpContext http,
            ActivateTenantHandler handler,
            CancellationToken ct) =>
        {
            if (!OperatorContextFactory.TryFrom(http, out var actor))
                return Results.BadRequest(new { error = "platform.operator_identity_missing" });

            await handler.HandleAsync(new ActivateTenantCommand(new TenantId(id), actor!, request.Reason ?? string.Empty), ct);
            return Results.Ok(new { tenantId = id, action = "activated" });
        });

        group.MapPost("/{id:guid}/deactivate", async (
            Guid id,
            [FromBody] TenantActionRequest request,
            HttpContext http,
            DeactivateTenantHandler handler,
            CancellationToken ct) =>
        {
            if (!OperatorContextFactory.TryFrom(http, out var actor))
                return Results.BadRequest(new { error = "platform.operator_identity_missing" });

            await handler.HandleAsync(new DeactivateTenantCommand(new TenantId(id), actor!, request.Reason ?? string.Empty), ct);
            return Results.Ok(new { tenantId = id, action = "deactivated" });
        });

        return app;
    }
}

internal sealed record TenantActionRequest(string? Reason);
