// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Seeding;

/// <summary>The host-only registrations of the Seeding area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class SeedingWebExtensions
{
    public static IServiceCollection AddSeedingWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // FlowOS#11048 layer 2 — the reset of a stand state to a new generation; reachable only through the signed stand-state door, which exists only where the verification stand is enabled.
        services.AddScoped<FlowOS.Web.Seeding.StandStateReset>();

        // FlowOS#11048 layer 3 — the weekly purge of archived generations. Registered everywhere so the heartbeat guard sees it; the worker does nothing unless the verification stand is on, and the purge itself refuses Production.
        services.AddScoped<FlowOS.Web.Seeding.StandGenerationPurge>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.ContentHubShowcaseScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoTeacherActivationScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoTeacherPreHostScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostActivationScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentFirstContactScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentFirstBookingScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentReturningScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoTeacherRegularCycleScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostFillingScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudiosWithScheduleScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoMembershipConsumptionScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentMembershipEndingScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentDebtScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentPaymentsScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentGoogleNoPhoneScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostFullRoomScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostDebtsAndRefundsScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostGatesAndAcquirersScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostProdLikeScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoTrialClassScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.ReferenceSyntezScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoBookableStandScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoSyntezAdScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoCollaborationScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandMembershipsScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandExtrasScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandClassesScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandStatesScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandRelationsScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHotelingScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoLearningPlansScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoSoloTeacherScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoTeacherStudentsScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudioClientsScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHelpArticlesScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostShopScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoSyntheticPhonesScenario>();

        // #7289 — the dataset the v3.1 mockup wave is drawn on; selected only by FLOWOS_SEED_PROFILE=mockups.
        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.MockupsScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.MockupsOperatorScenario>();

        services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.MockupsClassPartsScenario>();

        services.AddScoped<FlowOS.Web.Seeding.SeedRunner>();

        return services;
    }
}
