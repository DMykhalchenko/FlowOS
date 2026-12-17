// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Hiding;

/// <summary>The host-only registrations of the Hiding area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class HidingWebExtensions
{
    public static IServiceCollection AddHidingWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // #6533 — LearningPaths' points triggers, moved out of LearningPaths.Infrastructure's deleted
        // GamificationPointsAdapter/IPointsPort indirection: the outbox already drains StudentEnrolled/
        // StepCompleted/EnrollmentCompleted universally, so Gamification just needs a consumer for each.
        // #9975, DEC-139 — each consuming module's consumer of SubjectHidingChanged (it feeds that module's local hidden-actors projection) and the one replay that seeds them all.
        services.AddScoped<FlowOS.Web.Hiding.SubjectHidingChangedPractitionerHandler>();

        services.AddScoped<FlowOS.Web.Hiding.SubjectHidingChangedSchedulingHandler>();

        services.AddScoped<FlowOS.Web.Hiding.IHidingConsumer>(sp => sp.GetRequiredService<FlowOS.Web.Hiding.SubjectHidingChangedPractitionerHandler>());

        services.AddScoped<FlowOS.Web.Hiding.IHidingConsumer>(sp => sp.GetRequiredService<FlowOS.Web.Hiding.SubjectHidingChangedSchedulingHandler>());

        services.AddScoped<FlowOS.Web.Hiding.HidingProjectionSeeder>();

        return services;
    }
}
