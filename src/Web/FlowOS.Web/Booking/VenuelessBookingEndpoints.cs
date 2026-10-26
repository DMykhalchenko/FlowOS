// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #5159 — the self-service entry point for a venue-less (DEC-107/hoteling) ScheduleSlot: the participant's
// own authenticated action resolves their own PlatformActorId (DEC-032 — never an admin/host acting on
// someone else's behalf) and confirms a booking with no tenant/CRM concept involved at all. Deliberately a
// route of its own rather than a branch of PublicBookingEndpoints: that group is tenant-slug-scoped
// (`/public/{tenantSlug}/...`), which a venue-less slot has none of, and its POST /book resolves/creates a
// tenant-scoped CRM Client — a step this feature has no equivalent of (#5126 records ClientBase
// participation only).
internal static class VenuelessBookingEndpoints
{
    internal static IEndpointRouteBuilder MapVenuelessBookingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/venueless-events").RequireAuthorization();

        group.MapPost("/{slotId:guid}/book", async (
            Guid slotId,
            ClaimsPrincipal user,
            IScheduleSlotRepository slotRepo,
            IsActorSlotInstructorHandler isSlotInstructor,
            CreateVenuelessBookingHandler bookingHandler,
            CancellationToken ct) =>
        {
            var actorIdRaw = user.FindFirstValue("platform_actor_id");
            if (actorIdRaw is null || !Guid.TryParse(actorIdRaw, out var actorGuid))
                return Results.Unauthorized();

            var actorId = new PlatformActorId(actorGuid);

            var slot = await slotRepo.FindByIdAsync(new ScheduleSlotId(slotId), ct).ConfigureAwait(false);
            if (slot is null)
                return Results.NotFound(new { error = "schedule.slot_not_found" });

            // This door is for a venue-less slot ONLY. A tenant-scoped slot carries tenant concepts
            // (suspension, the tenant booking-acceptance gate, trial eligibility, memberships, email/phone
            // confirmation gates) that CreateForVenuelessEvent knows nothing about — routing one through
            // here would silently skip every one of them. PublicBookingEndpoints/EventDetailClient own
            // that path, unchanged.
            // #7480 layer 2: asked through the selector; a practitioner's leased-hall slot is still refused
            // until the call points are switched (layer 4).
            if (BookingRouteSelector.For(slot) is not { Kind: BookingRouteKind.Actor, TenantOfPlace: null })
                return Results.UnprocessableEntity(new { error = "booking.not_a_venueless_slot" });

            if (!slot.IsBookableAt(DateTimeOffset.UtcNow))
                return Results.NotFound(new { error = "schedule.slot_not_bookable" });

            // #3006 — asked before the booking attempt: the teacher of this class is refused a seat in it.
            var bookerIsSlotInstructor = await isSlotInstructor.HandleAsync(
                new IsActorSlotInstructorQuery(slot.Id, actorId), ct).ConfigureAwait(false);

            try
            {
                var booking = await bookingHandler.HandleAsync(
                    new CreateVenuelessBookingCommand(
                        actorId,
                        new SlotId(slotId),
                        slot.Capacity ?? 0,
                        bookerIsSlotInstructor,
                        slot.ScheduledRange.StartUtc,
                        SlotStatusIsBookingOpen: slot.Status == ScheduleSlotStatus.BookingOpen),
                    ct).ConfigureAwait(false);

                return Results.Ok(new VenuelessBookingConfirmedResponse(booking.Id, slot.Title, slot.ScheduledRange.StartUtc, slot.ScheduledRange.EndUtc));
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { error = ex.Message });
            }
        });

        return app;
    }
}

internal sealed record VenuelessBookingConfirmedResponse(Guid BookingId, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc);
