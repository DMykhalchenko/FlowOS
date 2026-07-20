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

            // #3104 — the booking is now read BEFORE the mark, not after, because marking is what spends
            // the visit: MarkAttendanceHandler consumes when Mark is Present and MembershipId has a value.
            // It was already being fetched here, only afterwards and only to award points.
            var booking = await bookingQuery.HandleAsync(
                new FlowOS.Modules.Booking.Application.Queries.GetBookingByIdQuery(
                    tenantId, new FlowOS.Modules.Booking.Domain.ValueObjects.BookingId(request.BookingId)), ct);

            // Pass the membership the booking RECORDED. Deliberately not "resolve the usable membership
            // now": that is a second independent choice, made after the person was already admitted, and
            // it can select a different membership than the one they were let in on. A null stays null —
            // it means either a pay-per-class booking or one predating #3108's column, and neither is a
            // reason to spend a membership nobody chose. Ruled 2026-07-20, see #3104.
            var record = await handler.HandleAsync(
                new MarkAttendanceCommand(
                    tenantId, new BookingId(request.BookingId), request.Mark, booking?.MembershipId), ct);

            // The attendance record is keyed by booking; the client awards points.
            if (record.Status == AttendanceStatus.Present.ToString() && booking is not null)
                await gamification.OnAttendancePresentAsync(tenantId, booking.ClientId, request.BookingId, ct);

            return Results.Ok(record);
        });

        return app;
    }
}

internal sealed record MarkAttendanceRequest(Guid BookingId, AttendanceMark Mark);
