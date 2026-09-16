// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Web.Admin;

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

        return app;
    }
}
