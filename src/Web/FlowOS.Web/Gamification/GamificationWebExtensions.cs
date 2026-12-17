// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Gamification;

/// <summary>The host-only registrations of the Gamification area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class GamificationWebExtensions
{
    public static IServiceCollection AddGamificationWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Gamification.GamificationTriggerService>();

        services.AddScoped<FlowOS.Web.Gamification.IRewardRulesClient, FlowOS.Web.Gamification.RewardRulesClient>();

        // #7398 / DEC-248 item 8 — attendance reaches Gamification: every sealed class, and every later change of its presence, reconciles the
        // attended-visit ledger, which issues FirstAttendance / TenAttendances and the owner's «N attendances» rules.
        services.AddScoped<FlowOS.Web.Gamification.AttendedVisitsReconciler>();

        // #7335 — one person's «Навчання» read (streak, twelve weeks, badges), composed from CRM, LearningPaths and Gamification.
        services.AddScoped<FlowOS.Web.Gamification.PersonAchievementsOverviewReader>();

        return services;
    }
}
