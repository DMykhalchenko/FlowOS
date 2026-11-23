// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.CRM;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;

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
            var tenant = await tenantRepo.FindBySlugAsync(tenantSlug, ct).ConfigureAwait(false);
            if (tenant is null) return Results.NotFound(new { error = "tenant.slug_not_found" });

            // #3745 — the launch gate: the storefront shows the schedule, but this HTTP API is a live
            // door around it (nothing in Web calls it — an external client could). Refused with a named
            // reason, not folded into the generic "not bookable" 404 below.
            if (!tenant.IsBookingOpen(DateTimeOffset.UtcNow))
                return Results.NotFound(new { error = "tenant.booking_not_open" });

            var slot = await slotRepo.FindAsync(new ScheduleSlotId(id), tenant.Id, ct);
            if (slot is null || !slot.IsBookableAt(DateTimeOffset.UtcNow))
                return Results.NotFound();

            var confirmed = await bookingRepo.CountConfirmedForSlotAsync(tenant.Id, new SlotId(id), ct);
            var available = ClassConfidentiality.SeatsToShow(slot.IsConfidential, slot.Capacity ?? 0, (slot.Capacity ?? 0) - confirmed);

            return Results.Ok(new SlotDetailDto(
                slot.Id.Value,
                slot.Title,
                slot.ScheduledRange.StartUtc,
                slot.ScheduledRange.EndUtc,
                slot.Capacity ?? 0,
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

        group.MapPost("/book/{slotId:guid}", async (
            string tenantSlug,
            Guid slotId,
            ClaimsPrincipal user,
            HttpRequest request,
            ITenantRepository tenantRepo,
            ITenantStatusQuery tenantStatus,
            SelfServiceBookingCheckout checkout,
            IScheduleSlotRepository slotRepo,
            ResolveOrCreateLinkedClientHandler resolveClient,
            CreateBookingHandler bookingHandler,
            IsActorSlotInstructorHandler isSlotInstructor,
            UsableMembershipLookup usableMembership,
            ActorEmailConfirmationLookup emailConfirmation,
            ActorPhoneConfirmationLookup phoneConfirmation,
            IStudentClient studentClient,
            IPractitionerClient practitionerClient,
            UserManager<FlowOSUser> userManager,
            ActorSlotBooker actorBooker,
            CancellationToken ct) =>
        {
            var actorIdRaw = user.FindFirstValue("platform_actor_id");
            if (actorIdRaw is null || !Guid.TryParse(actorIdRaw, out var actorGuid))
                return Results.Unauthorized();

            var email = user.FindFirstValue(ClaimTypes.Email)
                ?? user.FindFirstValue(ClaimTypes.Name);
            if (email is null) return Results.Unauthorized();

            var tenant = await tenantRepo.FindBySlugAsync(tenantSlug, ct).ConfigureAwait(false);
            if (tenant is null) return Results.NotFound(new { error = "tenant.slug_not_found" });

            var slot = await slotRepo.FindAsync(new ScheduleSlotId(slotId), tenant.Id, ct).ConfigureAwait(false);
            if (slot is null || !slot.IsBookableAt(DateTimeOffset.UtcNow))
                return Results.NotFound(new { error = "schedule.slot_not_bookable" });

            var status = await tenantStatus.GetStatusAsync(tenant.Id, ct).ConfigureAwait(false);
            var suspended = status == TenantStatus.Suspended;

            // #3006 — asked before the client is resolved: the teacher of this class is refused a seat in
            // it, and there is no reason to mint them a CRM client for a booking that cannot happen.
            var bookerIsSlotInstructor = await isSlotInstructor.HandleAsync(
                new IsActorSlotInstructorQuery(slot.Id, new PlatformActorId(actorGuid)), ct).ConfigureAwait(false);

            // #7480 — a practitioner's class in this studio's hall is booked by the practitioner's route, not the studio's: no CRM client
            // is minted for the booker here, and the studio-side gates (membership, trial, email/phone confirmation) do not apply (§9 Q3).
            if (actorBooker.CanBook(slot))
            {
                try
                {
                    var actorBooking = await actorBooker.BookAsync(slot, new PlatformActorId(actorGuid), bookerIsSlotInstructor, ct).ConfigureAwait(false);
                    return Results.Ok(new BookingConfirmedResponse(
                        actorBooking.Id, slot.Title, slot.ScheduledRange.StartUtc, slot.ScheduledRange.EndUtc, null));
                }
                catch (InvalidOperationException ex)
                {
                    return Results.UnprocessableEntity(new { error = ex.Message });
                }
            }

            try
            {
                // DEC-032: resolve or create a CRM Client linked to this platform actor.
                // The booking action itself constitutes consent to the tenant link.
                // #5017 — a brand-new client is named from the actor's own profile, not the email, when
                // one is on file (see LinkedClientIdentityResolver).
                var actorId = new PlatformActorId(actorGuid);
                var actorUser = await userManager.FindByIdAsync(actorGuid.ToString()).ConfigureAwait(false);
                var (displayName, phone) = await LinkedClientIdentityResolver.ResolveAsync(
                    studentClient, practitionerClient, actorUser, actorId, ct).ConfigureAwait(false);

                var crmClientId = await resolveClient.HandleAsync(
                    new ResolveOrCreateLinkedClientCommand(
                        tenant.Id,
                        actorId,
                        email,
                        displayName,
                        phone,
                        ClientOrigin.Booking),
                    ct).ConfigureAwait(false);

                // #3096 — null means pay-per-class, not a failure. Whether the booking then owes an online
                // payment is asked after it commits (#6336, below).
                var membershipId = await usableMembership
                    .FindForAsync(tenant.Id, crmClientId.Value, slotId, ct).ConfigureAwait(false);

                var booking = await bookingHandler.HandleAsync(
                    new CreateBookingCommand(
                        tenant.Id,
                        new ClientId(crmClientId.Value),
                        new SlotId(slotId),
                        slot.Capacity ?? 0,
                        suspended,
                        bookerIsSlotInstructor,
                        // #3067/#4343 — this path already refuses a cancelled/draft/started class via
                        // IsBookableAt above, so the aggregate guard is a second lock on a door this caller
                        // had bolted. That is the point: the rule now holds even for a caller that forgets,
                        // which is precisely how the in-app path came to book classes that were Cancelled,
                        // Draft, or already started.
                        SlotStartUtc: slot.ScheduledRange.StartUtc,
                        SlotStatusIsBookingOpen: slot.Status == ScheduleSlotStatus.BookingOpen,
                        SlotIsConfidential: slot.IsConfidential,
                        MembershipId: membershipId,
                        // #3745 — the launch gate, checked again here even though a gated tenant already
                        // 404s on GET /slots/{id} above: this POST is a door of its own, and the aggregate
                        // guard is the one lock a caller cannot forget to check.
                        TenantBookingClosed: !tenant.IsBookingOpen(DateTimeOffset.UtcNow),
                        // #4787 — reverses #3665's "registration is deliberately NOT gated on confirmation":
                        // booking now is. Account creation itself is untouched.
                        BookerEmailNotConfirmed: !await emailConfirmation.IsConfirmedAsync(actorGuid, ct).ConfigureAwait(false),
                        // #4788 — the phone half of the same gate. The lookup folds in the switch, so this
                        // is false for everyone until the owner turns the gate on.
                        BookerPhoneNotConfirmed: await phoneConfirmation.IsUnverifiedAndGatedAsync(actorGuid, ct).ConfigureAwait(false),
                        // #5317 — the escape from the email gate above: a proven number is the contact
                        // channel the gate exists to guarantee, and since DEC-116 (ruling 3 is DEC-117's)/DEC-121 (its SMS-only ruling 2 is DEC-122's) it is the account
                        // key while the email is optional recovery. Read without the gate switch, which is
                        // why this is a second call rather than a reuse of the one above.
                        BookerHasVerifiedPhone: await phoneConfirmation.HasVerifiedPhoneAsync(actorGuid, ct).ConfigureAwait(false),
                        SlotFormat: slot.Format,
                        AttendanceMode: AttendanceModeDefaults.For(slot.Format)),
                    ct).ConfigureAwait(false);

                // #6336 — this door CHARGES now: the caller is handed the checkout the studio's policy routes
                // this booking to, the same one the storefront page would render (door register in
                // BookingPaymentFlow.cs). Null when nothing is owed online. The return lands on the
                // storefront booking page, which resumes an unfinished checkout on its own (#3637).
                var baseUrl = $"{request.Scheme}://{request.Host}{request.PathBase}";
                var offer = await checkout.OfferAsync(
                    tenant.Id.Value, slotId, booking.Id, actorId, baseUrl,
                    returnUrl: $"{baseUrl}/s/{tenantSlug}/book/{slotId}?booked={booking.Id}", ct).ConfigureAwait(false);

                return Results.Ok(new BookingConfirmedResponse(
                    booking.Id, slot.Title, slot.ScheduledRange.StartUtc, slot.ScheduledRange.EndUtc,
                    offer is null ? null : new BookingPaymentResponse(offer.CheckoutUrl, offer.Required)));
            }
            catch (InvalidOperationException ex)
            {
                return Results.UnprocessableEntity(new { error = ex.Message });
            }
        }).RequireAuthorization();

        return app;
    }

    private static async Task<TenantId?> ResolveTenantAsync(
        ITenantRepository repo, string slug, CancellationToken ct)
    {
        var tenant = await repo.FindBySlugAsync(slug, ct).ConfigureAwait(false);
        return tenant?.Id;
    }
}

internal sealed record BookingConfirmedResponse(Guid BookingId, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, BookingPaymentResponse? Payment);
internal sealed record BookingPaymentResponse(string CheckoutUrl, bool Required);
internal sealed record SlotDetailDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    int Available);
