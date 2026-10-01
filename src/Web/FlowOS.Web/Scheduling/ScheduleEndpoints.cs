// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Web.Security;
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

        // The studio's schedule is MUTATED only by its staff (#2523). The group above requires nothing but
        // authentication, and the /admin/* page gate is not the gate — it is a curtain in front of an open
        // door: the pages are Host-gated, the HTTP surface was not, so any authenticated actor with a
        // resolvable tenant claim could create, open or cancel this studio's classes. Whatever protection
        // existed rested on a student happening not to carry a tenant claim, which is an accident of claim
        // issuance, not an authorization decision.
        // Reads stay on the group's plain authentication: they are what the pickers and calendars use.
        var staffOnly = new[] { AuthorizationPolicies.StudioStaff };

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
                new CreateScheduleSlotCommand(tenantId, request.Title, request.StartUtc, request.EndUtc, request.Capacity, request.Discipline, OpenForBooking: request.OpenForBooking), ct);
            return Results.Created($"/schedule/{slot.Id}", slot);
        }).RequireAuthorization(staffOnly);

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
        }).RequireAuthorization(staffOnly);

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
        }).RequireAuthorization(staffOnly);

        group.MapGet("/calendar", async (
            [FromQuery] DateTimeOffset from,
            [FromQuery] DateTimeOffset to,
            ClaimsPrincipal user,
            GetCalendarProjectionHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var calendar = await handler.HandleAsync(new GetCalendarProjectionQuery(tenantId, from, to, IncludeByInvitation: true), ct);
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
// #3787 — OpenForBooking mirrors CreateScheduleSlotCommand's own default (true, #3659) so an HTTP
// caller who omits it gets the same open-for-booking slot the admin form now creates by default,
// while still being able to opt into a Draft explicitly.
internal sealed record CreateSlotRequest(string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int Capacity, string Discipline, bool OpenForBooking = true);
internal sealed record CancelSlotRequest(string ReasonCode);
