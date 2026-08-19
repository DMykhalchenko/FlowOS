// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Attendance;

internal static class AttendanceEndpoints
{
    internal static IEndpointRouteBuilder MapAttendanceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/attendance").RequireAuthorization();

        group.MapGet("/{bookingId:guid}", async (
            Guid bookingId,
            ClaimsPrincipal user,
            GetAttendanceByBookingQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var record = await handler.HandleAsync(new GetAttendanceByBookingQuery(tenantId, new BookingId(bookingId)), ct);
            return record is null ? Results.NotFound() : Results.Ok(record);
        });

        group.MapPost("/", async (
            [FromBody] MarkAttendanceRequest request,
            ClaimsPrincipal user,
            MarkAttendanceHandler handler,
            FlowOS.Modules.Booking.Application.Queries.GetBookingByIdQueryHandler bookingQuery,
            FlowOS.Web.Gamification.GamificationTriggerService gamification,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var record = await handler.HandleAsync(
                new MarkAttendanceCommand(tenantId, new BookingId(request.BookingId), request.Mark), ct);

            // The attendance record is keyed by booking; resolve the client to award points.
            if (record.Status == AttendanceStatus.Present.ToString())
            {
                var booking = await bookingQuery.HandleAsync(
                    new FlowOS.Modules.Booking.Application.Queries.GetBookingByIdQuery(
                        tenantId, new FlowOS.Modules.Booking.Domain.ValueObjects.BookingId(request.BookingId)), ct);
                if (booking is not null)
                    await gamification.OnAttendancePresentAsync(tenantId, booking.ClientId, request.BookingId, ct);
            }

            return Results.Ok(record);
        });

        return app;
    }
}

internal sealed record MarkAttendanceRequest(Guid BookingId, AttendanceMark Mark);
