// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// S4 — Учитель / Активація (TRC-VERIFY-SCENARIOS-001)
// Seeds a verified teacher identity with a PractitionerProfile in Draft state (no discipline,
// not activated) so the Activation walkthrough starts at the profile-completion step.
// Idempotent: skips entirely if the demo-s4 tenant already exists.
internal sealed class DemoTeacherActivationScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-s4";
    public const string TeacherEmail = "s4.teacher@demo.flowos.ua";
    public const string DemoPassword = "Demo!S4#2026";

    public string Name => "demo-teacher-activation";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        // The studio and its default SPACE, together — a studio with no space can hold no class
        // (#2603): every slot below would throw `schedule.studio_has_no_space`.
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo S4 — Активація вчителя", TenantSlug, cancellationToken).ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20260104) };
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();

        // Verified teacher — past identity gate; profile activation is the next step.
        var teacher = FlowOSUser.CreateTenantUser(SeedPhones.For(TeacherEmail), tenantId, TeacherEmail);
        teacher.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(teacher, DemoPassword).ConfigureAwait(false), "S4 teacher");

        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(teacher, FlowOSRoles.Teacher).ConfigureAwait(false);

        var teacherActorId = new PlatformActorId(teacher.Id);

        // Create profile in Draft (no ActivatePractitionerProfile, no discipline) — walkthrough activates.
        await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(teacherActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
