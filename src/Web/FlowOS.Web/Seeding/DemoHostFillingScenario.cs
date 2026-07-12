using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// S8 — Хост / Заповнення (TRC-VERIFY-SCENARIOS-001)
// Seeds a host with a HostFacetActivation self-confirmed (1/2) and a practitioner ready to
// confirm (2/2). The walkthrough exercises: practitioner confirms → IsPresenceConfirmed=true.
// RES-010: mutual confirmation requires ≥2 distinct people.
// Idempotent: skips entirely if the demo-s8 tenant already exists.
internal sealed class DemoHostFillingScenario : ISeedScenario
{
    private const string TenantSlug = "demo-s8";
    public const string HostEmail = "s8.host@demo.flowos.ua";
    public const string PractitionerEmail = "s8.practitioner@demo.flowos.ua";
    public const string DemoPassword = "Demo!S8#2026";

    public string Name => "demo-host-filling";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        // The studio and its default SPACE, together — a studio with no space can hold no class
        // (#2603): every slot below would throw `schedule.studio_has_no_space`.
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo S8 — Заповнення слоту", TenantSlug, cancellationToken).ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20260108) };
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();

        var host = FlowOSUser.CreateTenantUser(HostEmail, tenantId);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "S8 host");

        var practitioner = FlowOSUser.CreateTenantUser(PractitionerEmail, tenantId);
        practitioner.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(practitioner, DemoPassword).ConfigureAwait(false), "S8 practitioner");

        var hostActorId = new PlatformActorId(host.Id);
        var practitionerActorId = new PlatformActorId(practitioner.Id);

        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Teacher).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);
        await userManager.AddToRoleAsync(practitioner, FlowOSRoles.Teacher).ConfigureAwait(false);

        // Host profile
        var hostProfileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(hostActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(hostProfileDto.Id), "Somatics", "Yoga"), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(hostProfileDto.Id)), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(hostActorId), cancellationToken)
            .ConfigureAwait(false);

        // Practitioner profile — the one who will confirm the host's activation during walkthrough.
        var practProfileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(practitionerActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(practProfileDto.Id), "Flow", "Yoga"), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(practProfileDto.Id)), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(practitionerActorId), cancellationToken)
            .ConfigureAwait(false);

        // Host opens activation and self-confirms (1/2).
        var activationId = await services.GetRequiredService<ActivateHostFacetForEventHandler>()
            .HandleAsync(new ActivateHostFacetForEventCommand(hostActorId, Location: null), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<RecordHostFacetConfirmationHandler>()
            .HandleAsync(new RecordHostFacetConfirmationCommand(activationId, hostActorId), cancellationToken)
            .ConfigureAwait(false);

        // Published slot — the practitioner can claim it during the walkthrough.
        var now = DateTimeOffset.UtcNow;
        var slotDto = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(
                tenantId,
                faker.Lorem.Sentence(3),
                now.AddDays(7),
                now.AddDays(7).AddHours(1.5),
                20,
                "Vinyasa"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<OpenSlotForBookingHandler>()
            .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slotDto.Id)), cancellationToken)
            .ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
