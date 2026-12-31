// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;

namespace FlowOS.Web.Hiding;

/// <summary>The host-only registrations and start-up seeding of the Hiding area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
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

    // #9975, DEC-139 item 7 — seed the hiding projection by replaying the outbox log. Called outside the applyMigrations block: that switch is false on a restart outside the deploy path, and «the
    // projection was never seeded» is exactly the state that empties the public catalogue. A failure is logged and leaves it not ready (fail closed, visible in the «hiding-projections» health
    // check); the next start tries again.
    public static async Task SeedHidingProjectionsAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;

        // A test host without one of the three stores has nothing to seed (#13911).
        if (await app.Environment.LacksTableAsync(app.Configuration, services.GetRequiredService<OutboxDbContext>(), "flowos.outbox_messages")
            || await app.Environment.LacksTableAsync(app.Configuration, services.GetRequiredService<PractitionerDbContext>(), "practitioner.hiding_projection_state")
            || await app.Environment.LacksTableAsync(app.Configuration, services.GetRequiredService<SchedulingDbContext>(), "scheduling.hiding_projection_state"))
        {
            return;
        }

        try
        {
            // #10012 — an account locked before the lock drove the hiding layer is mirrored first, so its SubjectHidingChanged is in the log the seeding replays.
            await services.GetRequiredService<AccountLockHidingBackfill>().RunAsync(CancellationToken.None);
            await services.GetRequiredService<HidingProjectionSeeder>().SeedAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            app.Logger.LogError(ex, "Hiding projections could not be seeded; the public reads that use them stay empty until they are (DEC-139 item 8)");
        }
    }
}
