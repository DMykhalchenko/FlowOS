// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using System.Security.Claims;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Gamification;

internal static class GamificationPointsEndpoints
{
    internal static IEndpointRouteBuilder MapGamificationPointsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/gamification/points", async (
            [FromQuery] Guid clientId,
            ClaimsPrincipal user,
            GetClientPointBalanceQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var balance = await handler.HandleAsync(
                new GetClientPointBalanceQuery(tenantId, GamificationSubject.OfClient(clientId)), ct);
            return Results.Ok(balance);
        }).RequireAuthorization();

        app.MapGet("/gamification/leaderboard", async (
            [FromQuery] int topN,
            ClaimsPrincipal user,
            GetLeaderboardQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var leaderboard = await handler.HandleAsync(new GetLeaderboardQuery(tenantId, topN), ct);
            return Results.Ok(leaderboard);
        }).RequireAuthorization();

        app.MapGet("/gamification/rewards", async (
            ClaimsPrincipal user,
            GetTenantRewardsQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var rewards = await handler.HandleAsync(new GetTenantRewardsQuery(tenantId), ct);
            return Results.Ok(rewards);
        }).RequireAuthorization();

        app.MapPost("/gamification/rewards", async (
            [FromBody] DefineRewardRequest request,
            ClaimsPrincipal user,
            DefineRewardHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var reward = await handler.HandleAsync(new DefineRewardCommand(tenantId, request.Name, request.PointCost), ct);
            return Results.Ok(reward);
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        app.MapPost("/gamification/rewards/{id:guid}/grant", async (
            Guid id,
            [FromBody] GrantRewardRequest request,
            ClaimsPrincipal user,
            GrantRewardHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var source = string.IsNullOrWhiteSpace(request.Source)
                ? $"manual:{id}:{request.ClientId}:{Guid.NewGuid()}"
                : request.Source;

            try
            {
                await handler.HandleAsync(
                    new GrantRewardCommand(tenantId, GamificationSubject.OfClient(request.ClientId), new RewardId(id), source), ct);
                return Results.NoContent();
            }
            catch (InvalidOperationException ex) when (ex.Message.StartsWith("gamification.", StringComparison.Ordinal))
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            // #2708 — a rejection this endpoint did not name is still a rejection, not a 500. The prefix
            // filter above only recognises this module's own codes; a command that reaches another
            // aggregate (a suspended tenant, say) would otherwise escape as an unhandled fault.
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        return app;
    }

    internal sealed record DefineRewardRequest(string Name, int PointCost);
    internal sealed record GrantRewardRequest(Guid ClientId, string? Source);
}
