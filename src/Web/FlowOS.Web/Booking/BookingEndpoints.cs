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

        group.MapGet("/slot", async (
            [FromQuery] Guid slotId,
            ClaimsPrincipal user,
            GetSlotBookingsQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var bookings = await handler.HandleAsync(
                new GetSlotBookingsQuery(tenantId, new SlotId(slotId)), ct);
            return Results.Ok(bookings);
        });

        group.MapPost("/", async (
            [FromBody] CreateBookingRequest request,
            ClaimsPrincipal user,
            CreateBookingHandler handler,
            SlotInstructorBookerCheck instructorCheck,
            FlowOS.Web.Gamification.GamificationTriggerService gamification,
            SlotStartLookup slotStart,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            // #3006 — same rule as the admin UI path: the booked-for client is resolved to a person before
            // the domain is asked, because this endpoint knows only a ClientId.
            var bookerIsSlotInstructor = await instructorCheck
                .ForClientAsync(tenantId, request.ClientId, request.SlotId, ct);

            // #3067 — server-resolved, never taken from the request: a caller-supplied start would let
            // anyone book a class that already happened by claiming it starts tomorrow.
            var slotStartUtc = await slotStart.FindStartUtcAsync(tenantId, request.SlotId, ct);
            if (slotStartUtc is null)
                return Results.BadRequest(new { error = "booking.slot_not_found" });

            var booking = await handler.HandleAsync(
                new CreateBookingCommand(
                    tenantId,
                    new ClientId(request.ClientId),
                    new SlotId(request.SlotId),
                    request.SlotCapacity,
                    TenantSuspended: false,
                    BookerIsSlotInstructor: bookerIsSlotInstructor,
                    SlotStartUtc: slotStartUtc.Value), ct);

            await gamification.OnBookingCreatedAsync(tenantId, booking.ClientId, booking.Id, ct);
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

        var waitlist = app.MapGroup("/bookings/waitlist").RequireAuthorization();

        waitlist.MapPost("/", async (
            [FromBody] JoinWaitlistRequest request,
            ClaimsPrincipal user,
            JoinWaitlistHandler handler,
            SlotStartLookup slotStart,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var slotStartUtc = await slotStart.FindStartUtcAsync(tenantId, request.SlotId, ct);
            if (slotStartUtc is null)
                return Results.BadRequest(new { error = "booking.slot_not_found" });

            var entry = await handler.HandleAsync(
                new JoinWaitlistCommand(tenantId, new ClientId(request.ClientId), new SlotId(request.SlotId), request.SlotCapacity, slotStartUtc.Value), ct);
            return Results.Created($"/bookings/waitlist/{entry.Id}", entry);
        });

        waitlist.MapGet("/", async (
            [FromQuery] Guid clientId,
            [FromQuery] Guid slotId,
            ClaimsPrincipal user,
            GetClientWaitlistEntryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var entry = await handler.HandleAsync(
                new GetClientWaitlistEntryQuery(tenantId, new ClientId(clientId), new SlotId(slotId)), ct);
            return entry is null ? Results.NotFound() : Results.Ok(entry);
        });

        waitlist.MapGet("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            GetWaitlistPositionHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var entry = await handler.HandleAsync(new GetWaitlistPositionQuery(tenantId, new WaitlistEntryId(id)), ct);
            return entry is null ? Results.NotFound() : Results.Ok(entry);
        });

        waitlist.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            LeaveWaitlistHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            await handler.HandleAsync(new LeaveWaitlistCommand(tenantId, new WaitlistEntryId(id)), ct);
            return Results.NoContent();
        });

        return app;
    }
}

internal sealed record CreateBookingRequest(Guid ClientId, Guid SlotId, int SlotCapacity);
internal sealed record CancelBookingRequest(DateTimeOffset ClassStartUtc, TimeSpan CancellationWindow, string ReasonCode);
internal sealed record JoinWaitlistRequest(Guid ClientId, Guid SlotId, int SlotCapacity);
