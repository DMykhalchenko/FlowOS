// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Security;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Application.Releases;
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
        var group = app.MapGroup("/bookings").RequireAuthorization(AuthorizationPolicies.StudioStaff);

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
            UsableMembershipLookup usableMembership,
            TrialEligibilityLookup trials,
            IReleaseFlagGate flags,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            // #3006 — same rule as the admin UI path: the booked-for client is resolved to a person before
            // the domain is asked, because this endpoint knows only a ClientId.
            var bookerIsSlotInstructor = await instructorCheck
                .ForClientAsync(tenantId, request.ClientId, request.SlotId, ct);

            // #3067/#4343 — server-resolved, never taken from the request: a caller-supplied start would let
            // anyone book a class that already happened by claiming it starts tomorrow, and the same goes
            // for status (a caller could claim a Cancelled slot is open).
            var slotFacts = await slotStart.FindBookingFactsAsync(tenantId, request.SlotId, ct);
            // #11776, DEC-276 — the same refusal as the admin client's: a teacher's class the actor route holds is not the studio's to book.
            if (slotFacts is null || slotFacts.Value.IsClosedToTheStudio(flags))
                return Results.BadRequest(new { error = "booking.slot_not_found" });

            // #3096 — null means pay-per-class, not a failure.
            // #5569 — this door does not charge, by design: it books for a named ClientId under a tenant
            // context, which is the studio recording a booking at its own desk, not a student buying a
            // seat. Door register: FlowOS.Web.Payments.BookingPaymentFlow.
            var membershipId = await usableMembership.FindForAsync(tenantId, request.ClientId, request.SlotId, ct);

            // #12059 (owner 03.12) — the same first-class right as the host's UI door (BookingAdminClient.CreateBookingAsync).
            var facts = slotFacts.Value;
            var trial = await trials.ResolveAsync(tenantId, request.ClientId, request.SlotId, facts.Discipline, facts.PriceKopecks, facts.EventType, ct);

            var booking = await handler.HandleAsync(
                new CreateBookingCommand(
                    tenantId,
                    new ClientId(request.ClientId),
                    new SlotId(request.SlotId),
                    request.SlotCapacity,
                    TenantSuspended: false,
                    BookerIsSlotInstructor: bookerIsSlotInstructor,
                    SlotStartUtc: slotFacts.Value.StartUtc,
                    SlotStatusIsBookingOpen: slotFacts.Value.IsBookingOpen,
                    MembershipId: membershipId,
                    TrialRequested: trial.TrialApplies,
                    SlotIsRegularClass: TrialEligibilityLookup.IsRegularClass(facts.EventType),
                    HasPriorConfirmedBookingInDiscipline: trial.HasPriorInDiscipline,
                    TrialIsDiscounted: trial.IsDiscounted,
                    SlotFormat: slotFacts.Value.Format,
                    AttendanceMode: AttendanceModeDefaults.For(slotFacts.Value.Format))
                { Author = BookingAuthor.Host }, ct);

            await gamification.OnBookingCreatedAsync(tenantId, booking.ClientId, booking.Id, ct);
            return Results.Created($"/bookings/{booking.Id}", booking);
        });

        // #3082 — the caller gives the REASON and nothing else. It used to send `ClassStartUtc` and
        // `CancellationWindow` in the body, and `Booking.Cancel` computes its entire deadline from exactly
        // those two (`classStartUtc - cancellationWindow`) — so the caller supplied both the fact and the
        // rule it was checked against, and the guard could not fail for anyone who did not want it to.
        //
        // The rule this restores was already written, one file over, for the retired /admin/bookings form
        // (#2536, `IBookingAdminClient.CancelBookingWithReasonAsync`): the class start is a FACT OF THE
        // SLOT and the window is a STUDIO POLICY; neither is the caller's to give. It was applied there and
        // not to this endpoint. So this delegates to that path rather than restating it — a third copy of
        // the resolve-and-apply logic is how the two would drift apart again.
        group.MapDelete("/{id:guid}", async (
            Guid id,
            [FromBody] CancelBookingRequest request,
            ClaimsPrincipal user,
            IBookingAdminClient bookings,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var booking = await bookings.CancelBookingWithReasonAsync(tenantId, id, request.ReasonCode, ct);
            return Results.Ok(booking);
        });

        var waitlist = app.MapGroup("/bookings/waitlist").RequireAuthorization(AuthorizationPolicies.StudioStaff);

        waitlist.MapPost("/", async (
            [FromBody] JoinWaitlistRequest request,
            ClaimsPrincipal user,
            JoinWaitlistHandler handler,
            SlotInstructorBookerCheck instructorCheck,
            SlotStartLookup slotStart,
            IReleaseFlagGate flags,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            // #6379 — same resolve-and-pass as the booking-create endpoint above (#3006): this door
            // resolved nothing, so a class's own instructor could queue for their own full class through it
            // with no domain-level refusal at all.
            var bookerIsSlotInstructor = await instructorCheck
                .ForClientAsync(tenantId, request.ClientId, request.SlotId, ct);

            // #4350 — same server-resolved facts as the booking-create endpoint above (#3067/#4343): never
            // taken from the request.
            var slotFacts = await slotStart.FindBookingFactsAsync(tenantId, request.SlotId, ct);
            // #11777, DEC-276 — the booking door's refusal (#11776) holds for the queue too.
            if (slotFacts is null || slotFacts.Value.IsClosedToTheStudio(flags))
                return Results.BadRequest(new { error = "booking.slot_not_found" });

            var entry = await handler.HandleAsync(
                new JoinWaitlistCommand(tenantId, new ClientId(request.ClientId), new SlotId(request.SlotId), request.SlotCapacity,
                    slotFacts.Value.StartUtc, SlotStatusIsBookingOpen: slotFacts.Value.IsBookingOpen,
                    BookerIsSlotInstructor: bookerIsSlotInstructor, SlotIsIndividual: slotFacts.Value.IsIndividual), ct);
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
// #3082 — the two fields this used to carry are GONE, not validated. A value the caller must not be
// trusted with is best not accepted at all: a validated field still has to be got right at every call
// site, while an absent one cannot be got wrong.
internal sealed record CancelBookingRequest(string ReasonCode);
internal sealed record JoinWaitlistRequest(Guid ClientId, Guid SlotId, int SlotCapacity);
