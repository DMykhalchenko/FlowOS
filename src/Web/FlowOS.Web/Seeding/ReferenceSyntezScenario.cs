using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #2819 — the REFERENCE («эталон») seed profile for staging at this stage: a single, deliberately
// authored host studio «Сінтез», run by Маргарита Михальченко (flowos-syntez@flowos.org), teaching
// Хатха-йога on a 6-month recurring schedule. Like DemoStudiosWithScheduleScenario it provisions ONLY
// through application command handlers / domain factories (never raw SQL, ADR-0007) and is idempotent —
// it skips if the tenant slug already exists, so a re-run is a no-op. Unlike the demo stack this is ONE
// curated studio with explicit, not faked, identity and data.
internal sealed class ReferenceSyntezScenario : ISeedScenario
{
    // Six months of the recurring schedule so a reviewer sees a full season of booking-open classes.
    private const int ScheduleHorizonDays = 183;
    private const string Password = "Syntez!Ref#2026";
    private const string HostEmail = "flowos-syntez@flowos.org";
    private const string HostName = "Маргарита Михальченко";
    private const string Slug = "sintez";

    public string Name => "reference-syntez";

    // Хатха-йога — three classes EVERY day at 10:00, 16:00 and 19:00, each 2 hours (Smith, 2026-07-17;
    // was 3×/week Mon/Wed/Fri per #2819). One recurring schedule per (day-of-week × daily start time).
    private static readonly TimeSpan[] DailyStartTimes = [new(10, 0, 0), new(16, 0, 0), new(19, 0, 0)];

    private static readonly ScheduleSpec[] Schedules =
        Enum.GetValues<DayOfWeek>()
            .SelectMany(day => DailyStartTimes.Select(start =>
                new ScheduleSpec(day, start, new TimeSpan(2, 0, 0), "Хатха-йога", 12, "Hatha")))
            .ToArray();

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(Slug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        await tenantRepository.AddAsync(Tenant.Create(tenantId, "Сінтез", Slug), cancellationToken).ConfigureAwait(false);
        await tenantRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // вул. Юрківська, 28, Київ — a real address so every class in the feed happens somewhere (#2530).
        await services.GetRequiredService<UpdateStudioSettingsHandler>()
            .HandleAsync(new UpdateStudioSettingsCommand(
                tenantId, Actor: "seed", StreetAddress: "вул. Юрківська, 28", AddressLocality: "Київ",
                Telephone: null, GoogleBusinessProfileUrl: null, TimeZoneId: "Europe/Kyiv"), cancellationToken)
            .ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreateTenantUser(HostEmail, tenantId);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, Password).ConfigureAwait(false), "sintez host");
        var hostActorId = new PlatformActorId(host.Id);

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Teacher).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        // «Маргарита Михальченко» goes on the practitioner profile AND the linked studio instructor —
        // the account itself carries no name field (only the email / login).
        var profileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(hostActorId, HostName), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profileDto.Id), "Hatha", "Yoga"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(profileDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        // Host face + hall photo — reuse the first seeded asset if present; null when absent (media optional).
        if (SeedImages.Read(SeedImages.TeacherAvatars[0]) is { } avatar)
        {
            var avatarRef = await services.GetRequiredService<MediaUploadService>()
                .UploadAsync(avatar, MediaScope.ForPlatform(hostActorId), cancellationToken).ConfigureAwait(false);
            host.SetAvatar(avatarRef.Key);
            await userManager.UpdateAsync(host).ConfigureAwait(false);
        }

        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(hostActorId), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivateHostFacetForEventHandler>()
            .HandleAsync(new ActivateHostFacetForEventCommand(hostActorId, Location: null), cancellationToken)
            .ConfigureAwait(false);

        // #3328 — a URL, not a bare media key: Hall.PhotoUrl is rendered raw into an img src. This is the
        // REFERENCE profile, which is what staging runs, so the broken image was visible there too.
        string? hallPhoto = null;
        if (SeedImages.Read(SeedImages.HallPhotos[0]) is { } hallImage)
            hallPhoto = $"/media/{(await services.GetRequiredService<MediaUploadService>()
                .UploadAsync(hallImage, MediaScope.ForTenant(tenantId), cancellationToken).ConfigureAwait(false)).Key}";

        // Головний зал — 12 місць; обладнання: килимки, чаша, дошка з цвяхами (садху), чайна церемонія.
        var hallId = await services.GetRequiredService<CreateHallHandler>()
            .HandleAsync(new CreateHallCommand(tenantId, "Головний зал", 12,
                Equipment: "Килимки · чаша · дошка з цвяхами · чайна церемонія",
                PhotoUrl: hallPhoto, DisciplinesWelcomed: ["Hatha"]), cancellationToken)
            .ConfigureAwait(false);

        // #2866 — the admin disciplines gate reads the TENANT-level place_characteristics
        // (GetDisciplinesWelcomedAsync), not the hall's DisciplinesWelcomed above. Without this the эталон
        // host — the whole point of the reference profile — is redirected to the onboarding gate on every
        // /admin/* route. Mirror the studio's disciplines at the tenant level so its admin surfaces open.
        await services.GetRequiredService<SetDisciplinesWelcomedHandler>()
            .HandleAsync(new SetDisciplinesWelcomedCommand(tenantId, ["Hatha"], HostName), cancellationToken)
            .ConfigureAwait(false);

        var instructorDto = await services.GetRequiredService<CreateStudioInstructorHandler>()
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, HostName), cancellationToken)
            .ConfigureAwait(false);
        var instructorId = new StudioInstructorId(instructorDto.Id);
        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(new LinkInstructorActorCommand(tenantId, instructorId, hostActorId), cancellationToken)
            .ConfigureAwait(false);

        var createRecurring = services.GetRequiredService<CreateRecurringScheduleHandler>();
        var materialise = services.GetRequiredService<MaterialiseRecurringSlotsHandler>();
        var openBooking = services.GetRequiredService<OpenSlotForBookingHandler>();
        var now = DateTimeOffset.UtcNow;
        var to = now.AddDays(ScheduleHorizonDays);

        foreach (var template in Schedules)
        {
            var scheduleResult = await createRecurring
                .HandleAsync(new CreateRecurringScheduleCommand(
                    tenantId, template.Title, template.Discipline, template.Capacity, instructorId,
                    template.Day, template.StartTime, template.Duration, hallId), cancellationToken)
                .ConfigureAwait(false);

            var materialised = await materialise
                .HandleAsync(new MaterialiseRecurringSlotsCommand(
                    tenantId, new RecurringScheduleId(scheduleResult.ScheduleId), now, to, "Europe/Kyiv"), cancellationToken)
                .ConfigureAwait(false);

            foreach (var slotId in materialised.SlotIds)
                await openBooking
                    .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slotId)), cancellationToken)
                    .ConfigureAwait(false);
        }
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Reference seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }

    private sealed record ScheduleSpec(
        DayOfWeek Day, TimeSpan StartTime, TimeSpan Duration, string Title, int Capacity, string Discipline);
}
