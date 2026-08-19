// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Scheduling;

internal static class PractitionerScheduleEndpoints
{
    internal static IEndpointRouteBuilder MapPractitionerScheduleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/practitioner-schedule").RequireAuthorization();

        group.MapGet("/calendar", async (
            [FromQuery] DateTimeOffset from,
            [FromQuery] DateTimeOffset to,
            ClaimsPrincipal user,
            GetCollaborationsByActorHandler collaborationsHandler,
            GetPractitionerCalendarHandler calendarHandler,
            CancellationToken ct) =>
        {
            var actorId = ResolveActorId(user);
            if (actorId is null)
                return Results.Forbid();

            var collaborations = await collaborationsHandler
                .HandleAsync(new GetCollaborationsByActorQuery(actorId.Value), ct);

            var tenantIds = collaborations
                .Where(c => c.Status == "Active")
                .Select(c => new TenantId(c.TenantId))
                .ToList();

            var calendar = await calendarHandler
                .HandleAsync(new GetPractitionerCalendarQuery(tenantIds, from, to), ct);

            return Results.Ok(calendar);
        });

        return app;
    }

    private static PlatformActorId? ResolveActorId(ClaimsPrincipal user)
    {
        var value = user.FindFirst(FlowClaimTypes.PlatformActorId)?.Value;
        return value is not null && Guid.TryParse(value, out var guid)
            ? new PlatformActorId(guid)
            : null;
    }
}
