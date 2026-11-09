// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.CRM;

internal static class ClientEndpoints
{
    internal static IEndpointRouteBuilder MapClientEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/clients").RequireAuthorization(AuthorizationPolicies.StudioStaff);

        group.MapGet("", async (
            [FromQuery] string? search,
            [FromQuery] int page,
            [FromQuery] int pageSize,
            ClaimsPrincipal user,
            SearchClientsQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var clients = await handler.HandleAsync(
                new SearchClientsQuery(tenantId, search, PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)), ct);
            return Results.Ok(clients);
        });

        group.MapGet("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            GetClientQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var client = await handler.HandleAsync(new GetClientQuery(tenantId, new ClientId(id)), ct);
            return client is null ? Results.NotFound() : Results.Ok(client);
        });

        group.MapPost("/", async (
            [FromBody] CreateClientRequest request,
            ClaimsPrincipal user,
            CreateClientHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var client = await handler.HandleAsync(
                new CreateClientCommand(tenantId, request.FirstName, request.LastName, request.Email, request.Phone, request.GdprConsentGiven), ct);
            return Results.Created($"/clients/{client.Id}", client);
        });

        group.MapPut("/{id:guid}", async (
            Guid id,
            [FromBody] UpdateClientProfileRequest request,
            ClaimsPrincipal user,
            UpdateClientProfileHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var client = await handler.HandleAsync(
                new UpdateClientProfileCommand(tenantId, new ClientId(id), request.FirstName, request.LastName, request.Email, request.Phone), ct);
            return Results.Ok(client);
        });

        group.MapPost("/{id:guid}/inactivate", async (
            Guid id,
            ClaimsPrincipal user,
            InactivateClientHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var client = await handler.HandleAsync(new InactivateClientCommand(tenantId, new ClientId(id)), ct);
            return Results.Ok(client);
        });

        group.MapPost("/{id:guid}/reactivate", async (
            Guid id,
            ClaimsPrincipal user,
            ReactivateClientHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var client = await handler.HandleAsync(new ReactivateClientCommand(tenantId, new ClientId(id)), ct);
            return Results.Ok(client);
        });

        return app;
    }
}

internal sealed record CreateClientRequest(string FirstName, string LastName, string Email, string? Phone, bool GdprConsentGiven = false);
internal sealed record UpdateClientProfileRequest(string FirstName, string LastName, string Email, string? Phone);
