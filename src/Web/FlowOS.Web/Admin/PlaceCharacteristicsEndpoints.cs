// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Web.Security;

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

            var actor = OperatorContextFactory.ActorRef(user, "admin"); // #12190 (DEC-137 §7) — the account id, never the e-mail claim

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

        group.MapGet("/amenities", async (
            ClaimsPrincipal user,
            GetPlaceAmenitiesHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.Forbid();

            var dto = await handler.HandleAsync(new GetPlaceAmenitiesQuery(tenantId), ct);
            return Results.Ok(new { amenities = dto.Amenities, own = dto.OwnAmenities });
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPut("/amenities", async (
            AmenitiesRequest request,
            ClaimsPrincipal user,
            SetPlaceAmenitiesHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.Forbid();

            var actor = OperatorContextFactory.ActorRef(user, "admin"); // #12190 (DEC-137 §7) — the account id, never the e-mail claim

            try
            {
                var dto = await handler.HandleAsync(
                    new SetPlaceAmenitiesCommand(tenantId, request.Amenities ?? [], request.Own ?? [], actor), ct);
                return Results.Ok(new { amenities = dto.Amenities, own = dto.OwnAmenities });
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapGet("/nearby", async (
            ClaimsPrincipal user,
            GetPlaceNearbyHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.Forbid();

            var dto = await handler.HandleAsync(new GetPlaceNearbyQuery(tenantId), ct);
            return Results.Ok(new { nearby = dto.Nearby });
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        group.MapPut("/nearby", async (
            NearbyRequest request,
            ClaimsPrincipal user,
            SetPlaceNearbyHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.Forbid();

            var actor = OperatorContextFactory.ActorRef(user, "admin"); // #12190 (DEC-137 §7) — the account id, never the e-mail claim

            try
            {
                var dto = await handler.HandleAsync(new SetPlaceNearbyCommand(tenantId, request.Nearby ?? [], actor), ct);
                return Results.Ok(new { nearby = dto.Nearby });
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName);

        return app;
    }

    internal sealed record NearbyRequest(IReadOnlyList<PlaceNearbyItemDto>? Nearby);

    internal sealed record AmenitiesRequest(IReadOnlyList<PlaceAmenityDto>? Amenities, IReadOnlyList<OwnAmenityDto>? Own);

    internal sealed record DisciplinesWelcomedRequest(IReadOnlyList<string> Disciplines);
}
