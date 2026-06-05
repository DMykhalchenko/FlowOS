using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Booking;

internal static class PublicBookingEndpoints
{
    internal static IEndpointRouteBuilder MapPublicBookingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/public/{tenantSlug}").RequireRateLimiting("anonymous");

        group.MapGet("/slots", async (
            string tenantSlug,
            [FromQuery] DateTimeOffset from,
            [FromQuery] DateTimeOffset to,
            ITenantRepository tenantRepo,
            GetAvailableSlotsHandler handler,
            IBookingRepository bookingRepo,
            CancellationToken ct) =>
        {
            var tenantId = await ResolveTenantAsync(tenantRepo, tenantSlug, ct);
            if (tenantId is null) return Results.NotFound(new { error = "tenant.slug_not_found" });

            var slots = await handler.HandleAsync(
                new GetAvailableSlotsQuery(tenantId.Value, from, to),
                slotId => bookingRepo.CountConfirmedForSlotAsync(tenantId.Value, new SlotId(slotId), ct),
                ct);

            return Results.Ok(slots);
        });

        group.MapGet("/slots/{id:guid}", async (
            string tenantSlug,
            Guid id,
            ITenantRepository tenantRepo,
            IScheduleSlotRepository slotRepo,
            IBookingRepository bookingRepo,
            CancellationToken ct) =>
        {
            var tenantId = await ResolveTenantAsync(tenantRepo, tenantSlug, ct);
            if (tenantId is null) return Results.NotFound(new { error = "tenant.slug_not_found" });

            var slot = await slotRepo.FindAsync(new ScheduleSlotId(id), tenantId.Value, ct);
            if (slot is null || slot.Status != FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.BookingOpen)
                return Results.NotFound();

            var confirmed = await bookingRepo.CountConfirmedForSlotAsync(tenantId.Value, new SlotId(id), ct);
            var available = slot.Capacity - confirmed;

            return Results.Ok(new SlotDetailDto(
                slot.Id.Value,
                slot.TimeRange.StartUtc,
                slot.TimeRange.EndUtc,
                slot.Capacity,
                Math.Max(0, available)));
        });

        group.MapGet("/calendar", async (
            string tenantSlug,
            [FromQuery] DateTimeOffset from,
            [FromQuery] DateTimeOffset to,
            ITenantRepository tenantRepo,
            GetCalendarProjectionHandler handler,
            CancellationToken ct) =>
        {
            var tenantId = await ResolveTenantAsync(tenantRepo, tenantSlug, ct);
            if (tenantId is null) return Results.NotFound(new { error = "tenant.slug_not_found" });

            var calendar = await handler.HandleAsync(
                new GetCalendarProjectionQuery(tenantId.Value, from, to), ct);

            return Results.Ok(calendar);
        });

        return app;
    }

    private static async Task<TenantId?> ResolveTenantAsync(
        ITenantRepository repo, string slug, CancellationToken ct)
    {
        var tenant = await repo.FindBySlugAsync(slug, ct).ConfigureAwait(false);
        return tenant?.Id;
    }
}

internal sealed record SlotDetailDto(
    Guid Id,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    int Available);
