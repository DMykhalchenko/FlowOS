using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Booking;

internal static class BookingEndpoints
{
    internal static IEndpointRouteBuilder MapBookingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/bookings").RequireAuthorization();

        group.MapGet("/", async (
            [FromQuery] Guid clientId,
            [FromQuery] int page,
            [FromQuery] int pageSize,
            ClaimsPrincipal user,
            GetClientBookingsQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var bookings = await handler.HandleAsync(
                new GetClientBookingsQuery(tenantId, new ClientId(clientId), PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)), ct);
            return Results.Ok(bookings);
        });

        group.MapPost("/", async (
            [FromBody] CreateBookingRequest request,
            ClaimsPrincipal user,
            CreateBookingHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var booking = await handler.HandleAsync(
                new CreateBookingCommand(
                    tenantId,
                    new ClientId(request.ClientId),
                    new SlotId(request.SlotId),
                    request.SlotCapacity,
                    TenantSuspended: false), ct);
            return Results.Created($"/bookings/{booking.Id}", booking);
        });

        group.MapDelete("/{id:guid}", async (
            Guid id,
            [FromBody] CancelBookingRequest request,
            ClaimsPrincipal user,
            CancelBookingHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var booking = await handler.HandleAsync(
                new CancelBookingCommand(
                    tenantId,
                    new BookingId(id),
                    request.ClassStartUtc,
                    request.CancellationWindow,
                    request.ReasonCode), ct);
            return Results.Ok(booking);
        });

        return app;
    }
}

internal sealed record CreateBookingRequest(Guid ClientId, Guid SlotId, int SlotCapacity);
internal sealed record CancelBookingRequest(DateTimeOffset ClassStartUtc, TimeSpan CancellationWindow, string ReasonCode);
