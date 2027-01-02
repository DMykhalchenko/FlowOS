// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

/// <summary>The host-only registrations of the Booking area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class BookingWebExtensions
{
    public static IServiceCollection AddBookingWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // #10012 — the booking write asks the same hiding read the lists use.
        services.AddScoped<FlowOS.Modules.Booking.Application.Hiding.ISlotHidingGate, FlowOS.Web.Adapters.SlotHidingGate>();

        // #14124 — an individual class is one seat, online or in the hall.
        services.AddScoped<FlowOS.Modules.Booking.Application.Seats.ISlotSeatRule, FlowOS.Web.Adapters.SlotSeatRule>();

        // DEC-281 — the platform terms and policy a guest agrees to by booking.
        services.AddScoped<FlowOS.Web.Booking.IPlatformConsentResolver, FlowOS.Web.Booking.PlatformConsentResolver>();

        services.AddScoped<FlowOS.Web.Booking.IPlatformConsentStanding, FlowOS.Web.Booking.PlatformConsentStanding>();

        // #7675 — the student's note for the leader of the class: written by the student, read by the leader only.
        services.AddScoped<FlowOS.Web.Booking.IBookingStudentNoteClient, FlowOS.Web.Booking.BookingStudentNoteClient>();

        services.AddScoped<FlowOS.Web.Booking.IClassRosterClient, FlowOS.Web.Booking.ClassRosterClient>();

        services.AddScoped<FlowOS.Web.Booking.IOwnClassRosterClient, FlowOS.Web.Booking.OwnClassRosterClient>();

        services.AddScoped<FlowOS.Web.Booking.IOwnClassAddClient, FlowOS.Web.Booking.OwnClassAddClient>();

        services.AddScoped<FlowOS.Web.Booking.IOwnClassPaymentClient, FlowOS.Web.Booking.OwnClassPaymentClient>();

        services.AddScoped<FlowOS.Web.Booking.ILeaderAddClient, FlowOS.Web.Booking.LeaderAddClient>();

        // #3006 — resolves a booked-for CRM client to the person behind it, for the staff paths that never see a
        // PlatformActorId. Composed in Web because it spans CRM and Scheduling (#1904).
        services.AddScoped<FlowOS.Web.Booking.SlotInstructorBookerCheck>();

        // #3067 — resolves a slot's start for the booking paths that hold only a SlotId, so the past-class guard
        // measures against a server-resolved instant rather than one the caller supplied.
        services.AddScoped<FlowOS.Web.Booking.SlotStartLookup>();

        services.AddScoped<FlowOS.Web.Booking.ISlotFormatLookup, FlowOS.Web.Booking.SlotFormatLookup>();

        services.AddScoped<FlowOS.Web.Booking.UsableMembershipLookup>();

        // #3257 — per-discipline free-trial eligibility, composed across Payments/Booking/Scheduling in the host.
        services.AddScoped<FlowOS.Web.Booking.TrialEligibilityLookup>();

        // DEC-133 (#5894) — the CRM client a booking resolves is built from the account, not from claims.
        services.AddScoped<FlowOS.Web.Booking.ILinkedClientCommandLookup, FlowOS.Web.Booking.LinkedClientCommandLookup>();

        services.AddScoped<FlowOS.Web.Booking.IBookingPersonalLinkClient, FlowOS.Web.Booking.BookingPersonalLinkClient>();

        // #6523 Part 3 — the Blazor-Server-side counterpart of VenuelessBookingEndpoints.cs's own minimal-API route.
        services.AddScoped<FlowOS.Web.Booking.IVenuelessBookingClient, FlowOS.Web.Booking.VenuelessBookingClient>();

        services.AddScoped<FlowOS.Web.Booking.ActorSlotBooker>();

        services.AddScoped<FlowOS.Web.Booking.IBookingWidgetSettingsClient, FlowOS.Web.Booking.BookingWidgetSettingsClient>();

        services.AddScoped<FlowOS.Web.Booking.IStudioPublicLinkClient, FlowOS.Web.Booking.StudioPublicLinkClient>();

        services.AddScoped<FlowOS.Web.Booking.IClassInvitationClient, FlowOS.Web.Booking.ClassInvitationClient>();

        services.AddScoped<FlowOS.Web.Booking.ITransferProposalClient, FlowOS.Web.Booking.TransferProposalClient>();

        services.AddScoped<FlowOS.Web.Booking.ITeacherInvitationClient, FlowOS.Web.Booking.TeacherInvitationClient>();

        // #6246 — shared by BookingPage's circuit call and PublicBookingGuestRegisterEndpoints' door; a plain
        // singleton rather than an AddRateLimiter policy because the circuit caller has no endpoint to attach one to.
        services.AddSingleton<FlowOS.Web.Booking.PublicBookingPhoneStandingRateLimiter>();

        // #6246 — captures the circuit's client IP once, at circuit-open time, for BookingPage's later interactive
        // use (HttpContext is gone by then). CircuitHandler registration is app-wide, not per-page.
        services.AddScoped<FlowOS.Web.Booking.PublicBookingCircuitClientIp>();

        return services;
    }
}
