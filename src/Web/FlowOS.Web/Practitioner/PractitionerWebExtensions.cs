// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Practitioner;

/// <summary>The host-only registrations of the Practitioner area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class PractitionerWebExtensions
{
    public static IServiceCollection AddPractitionerWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Practitioner.IConductedClassesClient, FlowOS.Web.Practitioner.ConductedClassesClient>();

        // D52-V2a (#9982) — the teacher's own visibility checklist and their new bookings by first source.
        services.AddScoped<FlowOS.Web.Practitioner.ITeacherVisibilityClient, FlowOS.Web.Practitioner.TeacherVisibilityClient>();

        services.AddScoped<FlowOS.Web.Practitioner.IHostPaymentClient, FlowOS.Web.Practitioner.HostPaymentClient>();

        services.AddScoped<FlowOS.Web.Practitioner.ITeacherPaymentClient, FlowOS.Web.Practitioner.TeacherPaymentClient>();

        services.AddScoped<FlowOS.Web.Practitioner.IHostCalendarClient, FlowOS.Web.Practitioner.HostCalendarClient>();

        services.AddScoped<FlowOS.Web.Practitioner.ILeaderInviteClient, FlowOS.Web.Practitioner.LeaderInviteClient>();

        services.AddScoped<FlowOS.Modules.Practitioner.Application.Commands.IInstructorInvitationDelivery, InstructorInvitationDelivery>();

        services.AddScoped<FlowOS.Web.Practitioner.IPremisesHallCreator, FlowOS.Web.Practitioner.PremisesHallCreator>();

        services.AddScoped<FlowOS.Web.Practitioner.IPremisesSpaceCreator, FlowOS.Web.Practitioner.PremisesSpaceCreator>();

        services.AddScoped<FlowOS.Web.Practitioner.PremisesWizardSession>();

        services.AddScoped<FlowOS.Modules.Practitioner.Application.Ports.IPractitionerPhotoFiles, FlowOS.Web.Practitioner.MediaPractitionerPhotoFiles>();

        services.AddScoped<FlowOS.Web.Practitioner.IGoogleMeetClient, FlowOS.Web.Practitioner.GoogleMeetClient>();

        // #4434 — the practitioner personal Google Calendar's push sync: creates an event on
        // SlotInstructorAssigned (once the instructor's platform identity is linked, DEC-032), removes it on
        // ClassCancelled. Both outbox event types already have a handler above (the studio shared-calendar
        // consumer for ClassCancelled, none yet for SlotInstructorAssigned) — IOutboxEventHandler dispatch is by
        // array per event type, so registering a second handler for the same type is additive, not a replacement.
        // #4570 — the one-refresh-one-retry wrapper every practitioner-side Google Calendar call goes through:
        // a 401 on a token whose stored expiry still looks fine is refreshed once and retried once. Web-layer
        // because it composes Integrations' exception type with Practitioner's credential (AGENTS.md).
        services.AddScoped<FlowOS.Web.Practitioner.PractitionerGoogleCalendarCall>();

        services.AddScoped<FlowOS.Web.Practitioner.PractitionerFlowOsCalendar>();

        // #4435 — the practitioner personal Google Calendar's pull sync: every 15 minutes, reads busy blocks off
        // each Connected integration's calendar and persists them; GetPractitionerCalendarConflictsHandler then
        // composes those against the practitioner's own Scheduling commitments (read-only conflict surfacing).
        // #4486 — the job also now writes each run's busy blocks into Scheduling's PractitionerAvailability
        // (UpdateAvailabilityBlocksCommand, #4479), which is what makes #4480's PractitionerAvailabilityGuard
        // non-inert. The Q1 scope cut this comment used to describe (no write into Scheduling) is retired.
        services.AddScoped<FlowOS.Web.Practitioner.PractitionerCalendarPullSyncJob>();

        services.AddScoped<FlowOS.Web.Practitioner.GetPractitionerCalendarConflictsHandler>();

        services.AddScoped<FlowOS.Web.Practitioner.PractitionerGateState>();

        return services;
    }
}
