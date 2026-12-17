// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Adapters;

namespace FlowOS.Web.Attendance;

/// <summary>The host-only registrations of the Attendance area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class AttendanceWebExtensions
{
    public static IServiceCollection AddAttendanceWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // #3145 — prompts each participant to the closing form when a class seals. Scope-isolated like the
        // consumption port above; composes Attendance's seal handlers with Notifications (#1904).
        services.AddScoped<FlowOS.Modules.Attendance.Application.Queries.IClassClosedNotificationPort, ClassClosedNotificationAdapter>();

        services.AddScoped<FlowOS.Modules.Attendance.Application.Queries.IRosterCorrectionNotificationPort, RosterCorrectionNotificationAdapter>();

        // #6362 — add a person to a class by their phone + a code they say aloud (canon: EventDetail → Adding a person by phone).
        services.AddScoped<FlowOS.Web.Attendance.IConductorPhoneAddClient, FlowOS.Web.Attendance.ConductorPhoneAddClient>();

        services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient, FlowOS.Web.Attendance.WalkInPaymentClient>();

        services.AddScoped<FlowOS.Web.Attendance.IWalkInAdmissionClient, FlowOS.Web.Attendance.WalkInAdmissionClient>();

        services.AddScoped<FlowOS.Web.Attendance.IWalkInUnmarkedClient, FlowOS.Web.Attendance.WalkInUnmarkedClient>();

        services.AddSingleton<FlowOS.Web.Attendance.ConductorPhoneAddRateLimiter>();

        // #3110 — projects a sealed class's outcome into the feed (viewer's own mark / host's count). Scope-
        // isolated (ADR-0014): it opens fresh child scopes, so it never shares the circuit's DbContext.
        services.AddScoped<FlowOS.Web.Attendance.ISlotAttendanceProjectionClient, FlowOS.Web.Attendance.SlotAttendanceProjectionClient>();

        // #3142 — classes become facts by the clock. The sweeper (scoped, resolved per tick) opens an occurrence
        // with the Host part Pending for a just-started published class; the hosted service is the timer around
        // it. Behind ClassLifecycleOptions.AutoOpenEnabled (default OFF) so it ships dark and is enabled per env.
        services.Configure<FlowOS.Web.Attendance.ClassLifecycleOptions>(
            configuration.GetSection(FlowOS.Web.Attendance.ClassLifecycleOptions.SectionName));

        services.AddScoped<FlowOS.Web.Attendance.ITenantHostResolver, FlowOS.Web.Attendance.IdentityTenantHostResolver>();

        services.AddScoped<FlowOS.Web.Attendance.ITenantHostLister, FlowOS.Web.Attendance.IdentityTenantHostResolver>();

        services.AddScoped<FlowOS.Web.Attendance.ClassLifecycleSweeper>();

        services.AddScoped<FlowOS.Web.Attendance.UnclosedOccurrenceReminderSweeper>();

        return services;
    }
}
