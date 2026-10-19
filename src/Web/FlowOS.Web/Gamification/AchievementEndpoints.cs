// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Gamification;

internal static class AchievementEndpoints
{
    internal static IEndpointRouteBuilder MapAchievementEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/achievements", async (
            [FromQuery] Guid clientId,
            [FromQuery] int page,
            [FromQuery] int pageSize,
            ClaimsPrincipal user,
            GetClientAchievementsQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var achievements = await handler.HandleAsync(
                new GetClientAchievementsQuery(tenantId, GamificationSubject.OfClient(clientId), PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)), ct);
            return Results.Ok(achievements);
        }).RequireAuthorization();

        return app;
    }
}
