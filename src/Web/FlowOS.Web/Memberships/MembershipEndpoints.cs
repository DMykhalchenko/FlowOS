using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Memberships;

internal static class MembershipEndpoints
{
    internal static IEndpointRouteBuilder MapMembershipEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/memberships").RequireAuthorization();

        group.MapGet("/", async (
            [FromQuery] Guid clientId,
            [FromQuery] int page,
            [FromQuery] int pageSize,
            ClaimsPrincipal user,
            GetClientMembershipsQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            var list = await handler.HandleAsync(new GetClientMembershipsQuery(tenantId, new MembershipClientId(clientId), PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)), ct);
            return Results.Ok(list);
        });

        group.MapPost("/", async (
            [FromBody] CreateMembershipRequest request,
            ClaimsPrincipal user,
            CreateMembershipHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            var dto = await handler.HandleAsync(
                new CreateMembershipCommand(tenantId, new MembershipClientId(request.ClientId),
                    request.PlanName, request.Visits, request.ValidFrom, request.ValidUntil), ct);
            return Results.Created($"/memberships/{dto.Id}", dto);
        });

        group.MapPost("/{id:guid}/suspend", async (
            Guid id,
            [FromBody] SuspendMembershipRequest request,
            ClaimsPrincipal user,
            SuspendMembershipHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            var dto = await handler.HandleAsync(new SuspendMembershipCommand(tenantId, new MembershipId(id), request.ReasonCode), ct);
            return Results.Ok(dto);
        });

        return app;
    }
}

internal sealed record CreateMembershipRequest(Guid ClientId, string PlanName, int Visits, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);
internal sealed record SuspendMembershipRequest(string ReasonCode);
