// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

/// <summary>The host-only registrations of the Scheduling area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class SchedulingWebExtensions
{
    public static IServiceCollection AddSchedulingWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Scheduling.CancelClassWithOutcomesService>();

        // #3058 — the single answer to "what does 19:00 mean". Singleton because it is one configured zone,
        // not per-request state; see StudioTime for why it is not a per-tenant lookup.
        services.AddSingleton<FlowOS.Web.Scheduling.StudioTime>();

        services.AddSingleton<FlowOS.Modules.Scheduling.Application.Commands.IScheduleTimeZone>(sp => sp.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>());

        // #7335 / DEC-403 — the weeks of a streak are Monday to Sunday on the same studio clock.
        services.AddSingleton<FlowOS.Modules.Gamification.Application.Rewards.IStreakTimeZone>(sp => sp.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>());

        // D52-X66 / DEC-433 (#12216) — the months of the online-payment limit, in the same studio zone as the weeks of the online-class quota.
        services.AddSingleton<FlowOS.Modules.Payments.Application.Quotas.IPaymentsTimeZone>(sp => sp.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>());

        services.AddScoped<FlowOS.Web.Scheduling.IMovedClassClient, FlowOS.Web.Scheduling.MovedClassClient>();

        services.AddSingleton<FlowOS.Web.Scheduling.StudioHomeHandoff>();
        services.AddSingleton(typeof(FlowOS.Web.Public.PrerenderHandoff<>));

        services.AddSingleton<FlowOS.Web.Scheduling.StudioHomeBeneathCache>();

        services.AddScoped<FlowOS.Web.Scheduling.IEventDetailClient, FlowOS.Web.Scheduling.EventDetailClient>();
        services.AddScoped<FlowOS.Web.Scheduling.IBookedClassClient, FlowOS.Web.Scheduling.BookedClassClient>();
        services.AddScoped<FlowOS.Web.Scheduling.IOpenClassClient, FlowOS.Web.Scheduling.OpenClassClient>();
        services.AddScoped<FlowOS.Web.Scheduling.IFamilyBookingClient, FlowOS.Web.Scheduling.FamilyBookingClient>();

        services.AddScoped<FlowOS.Web.Scheduling.IClassDefaultsClient, FlowOS.Web.Scheduling.ClassDefaultsClient>();

        services.AddScoped<FlowOS.Web.Scheduling.IOnlineWeekQuotaClient, FlowOS.Web.Scheduling.OnlineWeekQuotaClient>();

        services.AddScoped<FlowOS.Web.Scheduling.EventWizardSession>();

        services.AddScoped<FlowOS.Modules.Scheduling.Application.Commands.IConfidentialClassDefaults, FlowOS.Web.Scheduling.ConfidentialClassDefaults>();

        services.AddScoped<FlowOS.Web.Scheduling.ConfidentialClassStamper>();

        services.AddScoped<FlowOS.Modules.Scheduling.Application.Queries.IHallRentalClosure, FlowOS.Web.Leasing.HallRentalClosure>();

        services.AddScoped<FlowOS.Modules.Scheduling.Application.Queries.ISlotBookedCountReader, FlowOS.Web.Scheduling.SlotBookedCountReader>();

        // #7347 — moves a class whose alarm outlasted the space's threshold. Behind AlarmTransferOptions.Enabled (default OFF): nothing raises an alarm until #7348.
        services.Configure<FlowOS.Web.Scheduling.AlarmTransferOptions>(
            configuration.GetSection(FlowOS.Web.Scheduling.AlarmTransferOptions.SectionName));

        services.AddScoped<FlowOS.Web.Scheduling.AlarmTransferSweeper>();

        // #10378 / DEC-409 — the consumer of the alarm state: once a minute, the classes of the spaces in an alarm go into it and out of it. Behind Release.Integrations.AirAlarmSource.
        services.AddScoped<FlowOS.Web.Scheduling.AlarmConsumerSweeper>();

        services.AddScoped<FlowOS.Web.Scheduling.ISpaceAlarmNearClient, FlowOS.Web.Scheduling.SpaceAlarmNearClient>();

        services.AddScoped<FlowOS.Web.Scheduling.ISpaceAlarmClient, FlowOS.Web.Scheduling.SpaceAlarmClient>();

        services.AddScoped<FlowOS.Web.Scheduling.ISpaceTaughtDisciplinesClient, FlowOS.Web.Scheduling.SpaceTaughtDisciplinesClient>();

        // #3111 — the sign-up list with contacts. Scope-isolated like StudioSettingsClient (ADR-0014): it is
        // opened from EventDetail, which already has its own reads in flight on the circuit's DbContext.
        services.AddScoped<FlowOS.Web.Scheduling.ISignUpListClient, FlowOS.Web.Scheduling.SignUpListClient>();

        // D52-B1 / #10300 — «Скасувати, якщо мало записів»: the clock that checks a class at its moment, behind Release.Scheduling.MinBookingsCancel.
        services.AddScoped<FlowOS.Web.Scheduling.MinBookingsCancelSweeper>();

        services.AddScoped<FlowOS.Web.Scheduling.LowAttendanceWarningSweeper>();

        // ... and the Booking and CRM side (slice 1b): bookings, the queue, an accepted client invitation.
        services.AddScoped<FlowOS.Web.Scheduling.OccurrenceRelationActorResolver>();

        services.AddScoped<FlowOS.Web.Scheduling.OccurrenceRelationRebuilder>();

        services.AddScoped<FlowOS.Web.Scheduling.IFollowedOccurrences, FlowOS.Web.Scheduling.FollowedOccurrences>();

        services.AddScoped<FlowOS.Web.Scheduling.PersonOccurrenceReader>();

        services.AddScoped<FlowOS.Web.Scheduling.IEventAccessClient, FlowOS.Web.Scheduling.EventAccessClient>();

        services.AddScoped<FlowOS.Web.Scheduling.PendingSlotId>();

        services.AddScoped<FlowOS.Web.Scheduling.ISpaceMembershipCoverageClient, FlowOS.Web.Scheduling.SpaceMembershipCoverageClient>();

        return services;
    }
}
