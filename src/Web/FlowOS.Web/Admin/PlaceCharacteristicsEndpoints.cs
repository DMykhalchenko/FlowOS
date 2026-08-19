// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;

namespace FlowOS.Web.Admin;

internal static class PlaceCharacteristicsEndpoints
{
    internal static IEndpointRouteBuilder MapPlaceCharacteristicsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/place")
            .RequireAuthorization();

        group.MapGet("/disciplines", async (
            ClaimsPrincipal user,
            GetPlaceCharacteristicsHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.Forbid();

            var dto = await handler.HandleAsync(new GetPlaceCharacteristicsQuery(tenantId), ct);
            return Results.Ok(new { disciplines = dto?.DisciplinesWelcomed ?? [] });
        });

        group.MapPut("/disciplines", async (
            DisciplinesWelcomedRequest request,
            ClaimsPrincipal user,
            SetDisciplinesWelcomedHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.Forbid();

            var actor = user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue("sub") ?? "admin";

            try
            {
                var dto = await handler.HandleAsync(
                    new SetDisciplinesWelcomedCommand(tenantId, request.Disciplines, actor), ct);
                return Results.Ok(new { disciplines = dto.DisciplinesWelcomed });
            }
            catch (InvalidOperationException ex) when (ex.Message == "place.discipline_unknown")
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            // #2708 — every other domain code this endpoint never named lands here rather than as a 500.
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        return app;
    }

    internal sealed record DisciplinesWelcomedRequest(IReadOnlyList<string> Disciplines);
}
