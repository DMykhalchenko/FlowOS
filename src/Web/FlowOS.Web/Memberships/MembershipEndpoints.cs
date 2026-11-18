// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Memberships;

internal static class MembershipEndpoints
{
    internal static IEndpointRouteBuilder MapMembershipEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/memberships").RequireAuthorization(AuthorizationPolicies.StudioStaff);

        group.MapGet("/", async (
            [FromQuery] Guid clientId,
            [FromQuery] int page,
            [FromQuery] int pageSize,
            ClaimsPrincipal user,
            GetClientMembershipsQueryHandler handler,
            StudioTime studioTime,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            var list = await handler.HandleAsync(new GetClientMembershipsQuery(tenantId, new MembershipClientId(clientId), PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize), DateOnly.FromDateTime(studioTime.Today)), ct);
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
            StudioTime studioTime,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            var dto = await handler.HandleAsync(new SuspendMembershipCommand(tenantId, new MembershipId(id), request.ReasonCode, DateOnly.FromDateTime(studioTime.Today)), ct);
            return Results.Ok(dto);
        });

        return app;
    }
}

// #3084 — ValidFrom/ValidUntil arrive here as raw instants: any time of day, any UTC offset. That is
// deliberate and safe, but only because the DOMAIN normalises them (Membership.Create →
// NormaliseToDayBoundary, #3075): a membership boundary is a calendar DATE, and the aggregate collapses
// whatever it is handed to midnight UTC of the day the caller expressed.
//
// So do not add validation here expecting it to be the guarantee, and do not remove the normalisation
// expecting this shape to be pre-cleaned. A live database held `valid_until = 2026-08-15 20:03:44+00`,
// written through this endpoint — which is how the earlier claim that "the time component is always zero"
// was found to be false.
internal sealed record CreateMembershipRequest(Guid ClientId, string PlanName, int Visits, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);
internal sealed record SuspendMembershipRequest(string ReasonCode);
