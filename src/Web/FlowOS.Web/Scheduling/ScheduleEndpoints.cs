using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Scheduling;

internal static class ScheduleEndpoints
{
    internal static IEndpointRouteBuilder MapScheduleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/schedule").RequireAuthorization();

        group.MapGet("/", async (
            [FromQuery] int page,
            [FromQuery] int pageSize,
            ClaimsPrincipal user,
            GetTenantScheduleQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var slots = await handler.HandleAsync(new GetTenantScheduleQuery(tenantId, PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)), ct);
            return Results.Ok(slots);
        }).CacheOutput("tenant-schedule");

        group.MapPost("/", async (
            [FromBody] CreateSlotRequest request,
            ClaimsPrincipal user,
            CreateScheduleSlotHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var slot = await handler.HandleAsync(
                new CreateScheduleSlotCommand(tenantId, request.Title, request.StartUtc, request.EndUtc, request.Capacity, request.Discipline), ct);
            return Results.Created($"/schedule/{slot.Id}", slot);
        });

        group.MapPost("/{id:guid}/open", async (
            Guid id,
            ClaimsPrincipal user,
            OpenSlotForBookingHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var slot = await handler.HandleAsync(
                new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(id)), ct);
            return Results.Ok(slot);
        });

        group.MapDelete("/{id:guid}", async (
            Guid id,
            [FromBody] CancelSlotRequest request,
            ClaimsPrincipal user,
            CancelSlotHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var slot = await handler.HandleAsync(
                new CancelSlotCommand(tenantId, new ScheduleSlotId(id), request.ReasonCode), ct);
            return Results.Ok(slot);
        });

        group.MapGet("/calendar", async (
            [FromQuery] DateTimeOffset from,
            [FromQuery] DateTimeOffset to,
            ClaimsPrincipal user,
            GetCalendarProjectionHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var calendar = await handler.HandleAsync(new GetCalendarProjectionQuery(tenantId, from, to), ct);
            return Results.Ok(calendar);
        });

        group.MapGet("/{id:guid}/availability", async (
            Guid id,
            ClaimsPrincipal user,
            GetClassAvailabilityQueryHandler handler,
            IBookingRepository bookingRepository,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var availability = await handler.HandleAsync(
                new GetClassAvailabilityQuery(tenantId, new ScheduleSlotId(id)),
                slotId => bookingRepository.CountConfirmedForSlotAsync(tenantId, new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slotId), ct),
                ct);
            return availability is null ? Results.NotFound() : Results.Ok(availability);
        });

        return app;
    }
}

// #2507 — Discipline is required: a class without a practice reaches no student's feed.
internal sealed record CreateSlotRequest(string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int Capacity, string Discipline);
internal sealed record CancelSlotRequest(string ReasonCode);
