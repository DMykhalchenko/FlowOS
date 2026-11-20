// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// S6 — Учитель → Хост / Перехід (TRC-VERIFY-SCENARIOS-001)
// Seeds an active teacher with a single facet (Teacher only — no HostFacetActivation) so the
// Transition walkthrough can verify the facet-switcher shows only Teacher before Host activation.
// Idempotent: skips entirely if the demo-s6 tenant already exists.
internal sealed class DemoTeacherPreHostScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-s6";
    public const string TeacherEmail = "s6.teacher@demo.flowos.ua";
    public const string DemoPassword = "Demo!S6#2026";

    public string Name => "demo-teacher-pre-host";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        // The studio and its default SPACE, together — a studio with no space can hold no class
        // (#2603): every slot below would throw `schedule.studio_has_no_space`.
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo S6 — Перехід до хоста", TenantSlug, cancellationToken).ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20260106) };
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();

        var teacher = FlowOSUser.CreateTenantUser(SeedPhones.For(TeacherEmail), tenantId, TeacherEmail);
        teacher.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(teacher, DemoPassword).ConfigureAwait(false), "S6 teacher");

        var teacherActorId = new PlatformActorId(teacher.Id);

        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(teacher, FlowOSRoles.Teacher).ConfigureAwait(false);

        var profileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(teacherActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profileDto.Id), "Vinyasa", "Yoga"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(profileDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(teacherActorId), cancellationToken)
            .ConfigureAwait(false);

        // A few gallery items so the profile renders its feed-drum gallery live. Placeholder 1×1
        // PNGs over the thumb's washi gradient — enough to verify layout without bundling real photos.
        // Fully transparent (not a solid colour): stretched over the tile it must let the gradient
        // show through cleanly, not cast a colour tint that reads as a broken image (#2018 — the
        // previous placeholder was a semi-transparent cyan pixel, alien to the washi palette).
        var uploads = services.GetRequiredService<MediaUploadService>();
        var addGalleryItem = services.GetRequiredService<AddGalleryItemHandler>();
        var placeholderPng = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGNgYGBgAAAABQABpfZFQAAAAABJRU5ErkJggg==");
        for (var i = 0; i < 4; i++)
        {
            var mediaRef = await uploads.UploadAsync(
                new MediaContent(placeholderPng, "image/png"),
                MediaScope.ForPlatform(teacherActorId),
                cancellationToken).ConfigureAwait(false);
            await addGalleryItem.HandleAsync(
                new AddGalleryItemCommand(teacherActorId, mediaRef), cancellationToken).ConfigureAwait(false);
        }

        // No ActivateHostFacetForEventCommand — walkthrough activates the second facet.
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
