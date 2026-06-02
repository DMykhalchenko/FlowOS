using System.Security.Claims;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Web.Admin;

namespace FlowOS.Web.GDPR;

internal static class GdprEndpoints
{
    internal static IEndpointRouteBuilder MapGdprEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/gdpr").RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPost("/erase/{clientId:guid}", async (
            Guid clientId,
            ClaimsPrincipal user,
            EraseClientDataHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var dto = await handler.HandleAsync(new EraseClientDataCommand(tenantId, new ClientId(clientId)), ct);
            return Results.Ok(dto);
        });

        group.MapGet("/erasure-status/{clientId:guid}", async (
            Guid clientId,
            ClaimsPrincipal user,
            GetClientQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var client = await handler.HandleAsync(new GetClientQuery(tenantId, new ClientId(clientId)), ct);
            if (client is null)
                return Results.NotFound();

            return Results.Ok(new { clientId, isErased = client.IsErased });
        });

        return app;
    }
}
