using System.Security.Claims;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Web.Admin;

namespace FlowOS.Web.Gamification;

internal static class AchievementEndpoints
{
    internal static IEndpointRouteBuilder MapAchievementEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/achievements", async (
            [Microsoft.AspNetCore.Mvc.FromQuery] Guid clientId,
            ClaimsPrincipal user,
            GetClientAchievementsQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var achievements = await handler.HandleAsync(
                new GetClientAchievementsQuery(tenantId, new AchievementClientId(clientId)), ct);
            return Results.Ok(achievements);
        }).RequireAuthorization();

        return app;
    }
}
