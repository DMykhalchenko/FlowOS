// SPDX-License-Identifier: Apache-2.0
using Bogus;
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

// Demo stack — believable studio environment for stakeholder demos (#1801, TRC-VERIFY-SCENARIOS-001).
// Provisions FOUR fully-configured studios (tenant + host/practitioner + disciplines + hall + instructor),
// each carrying a MONTH of booking-open slots generated as weekly series — unlike the
// S1-S8 verification scenarios, which seed a single fixed-offset slot. Slots are produced through the
// CreateSlotSeriesHandler (the product's own series path), never raw SQL
// (ADR-0007 §1), and every occurrence is opened for booking. Idempotent per studio (skips a studio whose
// slug already exists), so a re-run is a no-op.
internal sealed class DemoStudiosWithScheduleScenario : ISeedScenario
{
    // ~5 weeks ahead so every weekday template yields ~4-5 occurrences = a full month of classes.
    private const int ScheduleHorizonDays = 35;
    private const string DemoPassword = "Demo!Studio#2026";

    public string Name => "demo-studios-with-schedule";

    private static readonly StudioSpec[] Studios =
    [
        new("demo-flow-kyiv", "Flow Studio — Київ", "flow.kyiv@demo.flowos.ua", 20260201,
            "Київ",
            ["Hatha", "Vinyasa"],
            [
                new(DayOfWeek.Monday, new(8, 0, 0), new(1, 0, 0), "Ранкова Хатха", 14, "Hatha"),
                new(DayOfWeek.Wednesday, new(8, 0, 0), new(1, 0, 0), "Ранкова Хатха", 14, "Hatha"),
                new(DayOfWeek.Tuesday, new(18, 30, 0), new(1, 15, 0), "Вечірня Виньяса", 16, "Vinyasa"),
                new(DayOfWeek.Thursday, new(18, 30, 0), new(1, 15, 0), "Вечірня Виньяса", 16, "Vinyasa"),
            ]),
        new("demo-prana-lviv", "Prana Pilates — Львів", "prana.lviv@demo.flowos.ua", 20260202,
            "Львів",
            ["Pilates", "Mat Pilates"],
            [
                new(DayOfWeek.Monday, new(10, 0, 0), new(0, 55, 0), "Mat Pilates", 12, "Mat Pilates"),
                new(DayOfWeek.Wednesday, new(10, 0, 0), new(0, 55, 0), "Mat Pilates", 12, "Mat Pilates"),
                new(DayOfWeek.Saturday, new(11, 0, 0), new(1, 0, 0), "Pilates — вихідний", 10, "Pilates"),
            ]),
        new("demo-sunrise-odesa", "Sunrise Yoga — Одеса", "sunrise.odesa@demo.flowos.ua", 20260203,
            "Одеса",
            ["Ashtanga", "Yin"],
            [
                new(DayOfWeek.Tuesday, new(7, 30, 0), new(1, 30, 0), "Ashtanga Mysore", 18, "Ashtanga"),
                new(DayOfWeek.Thursday, new(7, 30, 0), new(1, 30, 0), "Ashtanga Mysore", 18, "Ashtanga"),
                new(DayOfWeek.Sunday, new(9, 0, 0), new(1, 15, 0), "Yin & Restore", 16, "Yin"),
            ]),
        new("demo-lotus-dnipro", "Lotus Movement — Дніпро", "lotus.dnipro@demo.flowos.ua", 20260204,
            "Дніпро",
            ["Meditation", "Restorative"],
            [
                new(DayOfWeek.Wednesday, new(19, 0, 0), new(1, 0, 0), "Вечірня медитація", 20, "Meditation"),
                new(DayOfWeek.Friday, new(19, 0, 0), new(1, 0, 0), "Вечірня медитація", 20, "Meditation"),
                new(DayOfWeek.Saturday, new(17, 0, 0), new(1, 15, 0), "Restorative", 14, "Restorative"),
            ]),
    ];

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var now = SeedClock.Now(services);
        var index = 0;
        foreach (var studio in Studios)
            await SeedStudioAsync(services, studio, now, index++, cancellationToken).ConfigureAwait(false);
    }

    private static async Task SeedStudioAsync(
        IServiceProvider services,
        StudioSpec studio,
        DateTimeOffset now,
        int index,
        CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(studio.Slug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        await tenantRepository.AddAsync(Tenant.Create(tenantId, studio.Name, studio.Slug), cancellationToken).ConfigureAwait(false);
        await tenantRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // #2530 — the studio's city. Every demo tenant carried EMPTY address strings, so even once the
        // feed projected a class's place there was nothing to project: the row fell back to null and the
        // class went on happening nowhere.
        await services.GetRequiredService<UpdateStudioSettingsHandler>()
            .HandleAsync(new UpdateStudioSettingsCommand(
                tenantId, Actor: "seed", StreetAddress: null, AddressLocality: studio.City,
                Telephone: null, GoogleBusinessProfileUrl: null, TimeZoneId: "Europe/Kyiv",
                Coordinates: null), cancellationToken)
            .ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(studio.Seed) };
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(studio.HostEmail), tenantId, studio.HostEmail);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), $"{studio.Slug} host");
        var hostActorId = new PlatformActorId(host.Id);

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Teacher).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        var profileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(hostActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);

        var addDiscipline = services.GetRequiredService<AddDisciplineHandler>();
        foreach (var discipline in studio.Disciplines)
            await addDiscipline
                .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profileDto.Id), discipline, "Yoga"), cancellationToken)
                .ConfigureAwait(false);

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(profileDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        // Teacher avatar — the host is the studio's instructor; give them a real face so feed cards +
        // event detail render a photo, not a letter. Cycled across studios; skipped if the asset is absent.
        //
        // #2681 — the face goes on the PERSON, not on their practitioner profile. The bytes already lived
        // under MediaScope.ForPlatform(hostActorId); now the pointer does too.
        if (SeedImages.Read(SeedImages.TeacherAvatars[index % SeedImages.TeacherAvatars.Length]) is { } avatar)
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

        // Hall photo (зал) — cycled across studios; stored tenant-scoped, null when the asset is absent.
        // #3328 — a URL, not a bare media key. Hall.PhotoUrl is rendered RAW into an img src by its
        // consumers (VenuesPage, and the event-detail hero since #3304), so a bare `.Key` resolves against
        // the SPA router instead of /media/{reference} and every seeded hall showed a broken image. The
        // upload path (HostCalendarClient.UploadHallPhotoAsync) has always returned this shape; the
        // seeders were the ones out of contract.
        // PublicTenant, not Tenant (#4113): the hall photo is rendered on the anonymous public
        // booking page.
        string? hallPhoto = null;
        if (SeedImages.Read(SeedImages.HallPhotos[index % SeedImages.HallPhotos.Length]) is { } hallImage)
            hallPhoto = $"/media/{(await services.GetRequiredService<MediaUploadService>()
                .UploadAsync(hallImage, MediaScope.ForPublicTenant(tenantId), cancellationToken).ConfigureAwait(false)).Key}";

        // #2530 — the space declares the practices it welcomes (the studio's own), and every class it
        // hosts now happens THERE rather than nowhere.
        var hallId = await services.GetRequiredService<CreateHallHandler>()
            .HandleAsync(new CreateHallCommand(tenantId, "Головний зал", 20, Equipment: "Килимки · блоки · ремені",
                PhotoUrl: hallPhoto, DisciplinesWelcomed: studio.Disciplines), cancellationToken)
            .ConfigureAwait(false);

        // #3115 — the admin disciplines gate reads the TENANT-level place_characteristics
        // (AdminDisciplineGateState → GetDisciplinesWelcomedAsync), NOT the hall's DisciplinesWelcomed
        // just above. Without this row every demo host is redirected to /admin/settings/disciplines on
        // every /admin/* route, so no admin surface is reachable from a demo seed at all.
        //
        // #2866 diagnosed exactly this and fixed it — in ReferenceSyntezScenario only. The demo profile
        // kept the half that #2866 identified as insufficient, with the explanation sitting in the
        // sibling file. Nothing failed, because the gate is CORRECT behaviour for a studio that has
        // declared nothing; it reads as the product working, which is why it survived a year of
        // /admin/* screenshots that were quietly photographing the gate.
        await services.GetRequiredService<SetDisciplinesWelcomedHandler>()
            .HandleAsync(new SetDisciplinesWelcomedCommand(tenantId, studio.Disciplines, "seed"), cancellationToken)
            .ConfigureAwait(false);

        var instructorDto = await services.GetRequiredService<CreateStudioInstructorHandler>()
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);
        var instructorId = new StudioInstructorId(instructorDto.Id);
        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(new LinkInstructorActorCommand(tenantId, instructorId, hostActorId), cancellationToken)
            .ConfigureAwait(false);

        var createSeries = services.GetRequiredService<CreateSlotSeriesHandler>();
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
        var localNow = TimeZoneInfo.ConvertTime(now, zone);
        var until = now.AddDays(ScheduleHorizonDays);

        foreach (var template in studio.Schedules)
        {
            var daysAhead = ((int)template.Day - (int)localNow.DayOfWeek + 7) % 7;
            var firstLocal = localNow.Date.AddDays(daysAhead) + template.StartTime;
            if (firstLocal <= localNow.DateTime)
                firstLocal = firstLocal.AddDays(7);
            var startUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(firstLocal, DateTimeKind.Unspecified), zone), TimeSpan.Zero);

            await createSeries
                .HandleAsync(new CreateSlotSeriesCommand(
                    tenantId, template.Title, startUtc, startUtc + template.Duration, template.Capacity,
                    RecurrenceFrequency.Weekly, template.Discipline, UntilUtc: until,
                    InstructorId: instructorId, HallId: hallId), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }

    // The catalogue's declaration of what this scenario owns (FlowOS#11048): read from the specs, so it cannot drift from what is seeded.
    internal static IReadOnlyList<string> StudioSlugs => Studios.Select(s => s.Slug).ToList();

    internal static IReadOnlyList<string> StudioHostEmails => Studios.Select(s => s.HostEmail).ToList();

    private sealed record StudioSpec(
        string Slug,
        string Name,
        string HostEmail,
        int Seed,
        // #2530 — the city the studio is in. Tenants carried empty address strings, so every class in
        // every feed happened NOWHERE: the row's location slot had nothing to show even once the
        // projection carried it.
        string City,
        string[] Disciplines,
        ScheduleSpec[] Schedules);

    private sealed record ScheduleSpec(
        DayOfWeek Day,
        TimeSpan StartTime,
        TimeSpan Duration,
        string Title,
        int Capacity,
        // #2507 — every seeded class declares its practice. The titles always implied one («Ранкова
        // Хатха», «Mat Pilates»); nothing carried it into the data, so every materialised slot was
        // untagged and, once discovery began filtering by discipline (#2500), invisible to everyone.
        string Discipline);
}
