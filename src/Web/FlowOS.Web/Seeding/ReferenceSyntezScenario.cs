using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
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
// authored host studio «Синтез», run by Маргарита Михальченко (flowos-syntez@flowos.org), teaching
// Хатха-йога. #3356 — no schedule is seeded: the owner ruling is that the reference studio's schedule
// is added by hand on staging, not pre-baked, so this scenario stops at tenant/host/hall/instructor.
// Like DemoStudiosWithScheduleScenario it provisions ONLY through application command handlers /
// domain factories (never raw SQL, ADR-0007). Identity (tenant/host/hall/instructor) is idempotent by
// early-return only — it never revisits an existing tenant, so a re-run is a no-op there. Content pages
// are idempotent by slug instead (#3653) and are topped up on every run, existing tenant or not.
internal sealed class ReferenceSyntezScenario : ISeedScenario
{
    private const string Password = "Syntez!Ref#2026";
    private const string HostEmail = "flowos-syntez@flowos.org";
    private const string HostName = "Маргарита Михальченко";
    private const string Slug = "sintez";

    // вул. Юрківська, 28, Київ — a real address so every class in the feed happens somewhere (#2530).
    // The house number was the one disputed fact of this seed: the founder's materials never named it,
    // so it sat here unconfirmed. Confirmed by the owner on 2026-08-06 — the seed had it right.
    private const string StreetAddress = "вул. Юрківська, 28";
    private const string AddressLocality = "Київ";
    private const string TimeZoneId = "Europe/Kyiv";

    // The studio's own published number (#3662), given by the owner on 2026-08-06. The launch storefront
    // names calling as the primary way to reach the studio — booking does not open until 28.08 — so this
    // is the single contact path of the launch, not a detail.
    private const string Telephone = "+380633401101";

    public string Name => "reference-syntez";

    // #3653 — the identity half (tenant/host/hall/instructor) is provisioned once and never revisited:
    // re-running it against an existing tenant would recreate the host user and throw. The content-page
    // half is provisioned separately and is safe to top up on every run, existing tenant or not — so a
    // page added to this scenario later actually shows up on staging (where `sintez` already exists)
    // instead of only ever taking effect on a fresh database at release time (syntez-rnd, #3653 comment).
    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        var existingTenant = await tenantRepository.FindBySlugAsync(Slug, cancellationToken).ConfigureAwait(false);

        TenantId tenantId;
        PlatformActorId hostActorId;
        if (existingTenant is null)
        {
            (tenantId, hostActorId) = await ProvisionIdentityAsync(services, tenantRepository, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            tenantId = existingTenant.Id;
            var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
            var host = await userManager.FindByEmailAsync(HostEmail).ConfigureAwait(false)
                ?? throw new InvalidOperationException(
                    $"reference-syntez seed: tenant '{Slug}' exists but host user '{HostEmail}' is missing");
            hostActorId = new PlatformActorId(host.Id);
        }

        await TopUpStudioSettingsAsync(services, tenantRepository, cancellationToken).ConfigureAwait(false);
        await TopUpBookingGateAsync(services, tenantRepository, cancellationToken).ConfigureAwait(false);
        await SeedStudioAboutPageAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await SeedFounderBioPageAsync(services, hostActorId, cancellationToken).ConfigureAwait(false);
    }

    // #3721 — the studio settings are topped up on EVERY run, not only when the tenant is created.
    // They used to live inside ProvisionIdentityAsync, which `SeedAsync` calls only when the tenant is
    // absent: `sintez` has existed on staging for months, so the phone added by #3700 was deployed and
    // never applied, and the storefront rendered no call affordance — silently, because the block only
    // appears when the field is non-empty. The same shape #3653 already fixed one line down for the
    // content pages. A fact added to this seed must reach the reference tenant on the next run.
    //
    // Fill-if-missing, never overwrite: the owner edits these fields in /admin/settings, and a seed that
    // reasserted its own values on every boot would quietly revert them. Every field the command carries
    // is passed through — omitting one wipes the stored value (#3519), which is the trap this method
    // would otherwise walk into while fixing its twin.
    private static async Task TopUpStudioSettingsAsync(
        IServiceProvider services, ITenantRepository tenantRepository, CancellationToken cancellationToken)
    {
        var tenant = await tenantRepository.FindBySlugAsync(Slug, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"reference-syntez seed: tenant '{Slug}' is missing immediately after provisioning");

        if (StudioSettingsTopUpFor(tenant) is not { } command)
            return;

        await services.GetRequiredService<UpdateStudioSettingsHandler>()
            .HandleAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The top-up decision for one tenant: which command to issue, or <c>null</c> when every field this
    /// seed owns is already filled. Public because it is the part worth testing — the surrounding method
    /// is a repository read and a handler call, and the decision table (fill a gap, preserve an edit,
    /// write nothing) is what a regression would land in.
    /// </summary>
    public static UpdateStudioSettingsCommand? StudioSettingsTopUpFor(Tenant tenant)
    {
        var telephone = FillIfMissing(tenant.Telephone, Telephone);
        var streetAddress = FillIfMissing(tenant.StreetAddress, StreetAddress);
        var addressLocality = FillIfMissing(tenant.AddressLocality, AddressLocality);
        // TimeZoneId is non-nullable and starts at the platform default, so "missing" means "still UTC".
        var timeZoneId = tenant.TimeZoneId == Tenant.DefaultTimeZoneId ? TimeZoneId : tenant.TimeZoneId;

        if (telephone == tenant.Telephone
            && streetAddress == tenant.StreetAddress
            && addressLocality == tenant.AddressLocality
            && timeZoneId == tenant.TimeZoneId)
        {
            return null;
        }

        return new UpdateStudioSettingsCommand(
            tenant.Id, Actor: "seed", StreetAddress: streetAddress, AddressLocality: addressLocality,
            Telephone: telephone, GoogleBusinessProfileUrl: tenant.GoogleBusinessProfileUrl,
            TimeZoneId: timeZoneId,
            // No coordinates of its own: the seed types an address, it does not pick a Places suggestion,
            // and a hand-written lat/lng would be fabricated precision (backfill is #3520). Whatever the
            // tenant already holds is passed back rather than wiped.
            Coordinates: tenant.Coordinates);
    }

    private static string FillIfMissing(string? current, string seeded)
        => string.IsNullOrWhiteSpace(current) ? seeded : current;

    // #3745 — the owner ruling of 2026-08-06: the storefront shows the schedule from 15.08, but booking
    // acceptance opens on 28.08, studio-local midnight.
    private static readonly DateOnly BookingOpensDate = new(2026, 8, 28);

    // Fill-if-missing, the same discipline TopUpStudioSettingsAsync follows (#3721/#3724): once the gate
    // is set — by this seed or later by hand — a re-run must never revert it back to a past run's value.
    private static async Task TopUpBookingGateAsync(
        IServiceProvider services, ITenantRepository tenantRepository, CancellationToken cancellationToken)
    {
        var tenant = await tenantRepository.FindBySlugAsync(Slug, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"reference-syntez seed: tenant '{Slug}' is missing immediately after provisioning");

        if (BookingGateTopUpFor(tenant) is not { } command)
            return;

        await services.GetRequiredService<SetTenantBookingGateHandler>()
            .HandleAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The top-up decision for one tenant's booking gate — <c>null</c> once the field is set, by this seed
    /// or later by hand. Public because it is the part worth testing, the same shape as
    /// <see cref="StudioSettingsTopUpFor"/>.
    /// </summary>
    public static SetTenantBookingGateCommand? BookingGateTopUpFor(Tenant tenant)
    {
        if (tenant.BookingOpensAtUtc is not null)
            return null;

        var studioTz = TimeZoneInfo.FindSystemTimeZoneById(
            tenant.TimeZoneId == Tenant.DefaultTimeZoneId ? TimeZoneId : tenant.TimeZoneId);
        var localMidnight = BookingOpensDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var opensAtUtc = TimeZoneInfo.ConvertTimeToUtc(localMidnight, studioTz);

        return new SetTenantBookingGateCommand(tenant.Id, opensAtUtc);
    }

    private static async Task<(TenantId TenantId, PlatformActorId HostActorId)> ProvisionIdentityAsync(
        IServiceProvider services, ITenantRepository tenantRepository, CancellationToken cancellationToken)
    {
        var tenantId = TenantId.New();
        await tenantRepository.AddAsync(Tenant.Create(tenantId, "Синтез", Slug), cancellationToken).ConfigureAwait(false);
        await tenantRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The studio settings (address, phone, time zone) are NOT set here — `TopUpStudioSettingsAsync`
        // applies them on every run, so they reach a tenant that already exists too (#3721). Setting them
        // here as well would work on a fresh database and hide that this branch is the rare one.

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
        await services.GetRequiredService<CreateHallHandler>()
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

        return (tenantId, hostActorId);
    }

    // #3520 — the эталон profile's public content pages: the studio "about" page (tenant-owned,
    // /pages/sintez/{slug}) and the founder bio (actor-owned, portable, /p/{actor-slug}/pages/{slug}).
    // Copy is adapted from the founder's own grant-application text — kept to what a site visitor would
    // actually want to read; internal business-plan detail (SWOT, competitors, tax group, revenue
    // targets, marketing channels) is deliberately dropped, not carried over.
    //
    // #3653 — guarded by slug, not by the caller's early-return: SeedAsync now calls this on every run
    // (fresh tenant or existing), so a page added here later actually appears on staging instead of only
    // ever taking effect on a fresh database at release time.
    private static async Task SeedStudioAboutPageAsync(IServiceProvider services, TenantId tenantId, CancellationToken ct)
    {
        if (await services.GetRequiredService<IContentPageRepository>()
                .SlugExistsAsync(tenantId, FlowOS.Modules.ContentHub.Domain.ValueObjects.Slug.Create("pro-prostir"), ct).ConfigureAwait(false))
            return;

        IReadOnlyList<ContentBlockRequest> blocks =
        [
            Heading(1, "Простір «Синтез Йога»", level: 1),
            RichText(2,
                "«Синтез Йога» — простір комплексного відновлення у Подільському районі Києва " +
                "(вул. Юрківська, 28), за 5 хвилин від метро.\n\n" +
                "Ми поєднуємо групові заняття з йоги та тілесних практик, звукові медитації, дихальні " +
                "техніки й тематичні майстер-класи в одному безпечному просторі — щоб не збирати послуги " +
                "по різних місцях, а отримувати системну підтримку там, де комфортно."),
            Heading(3, "Наш підхід", level: 3),
            RichText(4,
                "Заняття будуються на поєднанні професійного викладання йоги з медичними знаннями в " +
                "галузі анатомії, фізіології та біомеханіки — безпечно, обґрунтовано і з увагою до " +
                "індивідуальних особливостей кожного учасника. Невеликі групи дозволяють приділяти " +
                "достатньо уваги кожній людині."),
            Heading(5, "Абонементи", level: 3),
            RichText(6,
                "Познайомитися з простором можна на пробному занятті за 300 грн. Далі — абонементи на " +
                "4, 8 або 12 занять: що більше відвідувань, то нижча вартість одного заняття."),
        ];

        var page = await services.GetRequiredService<CreateContentPageHandler>()
            .HandleAsync(new CreateContentPageCommand(tenantId, "pro-prostir", "Про простір «Синтез Йога»", blocks), ct)
            .ConfigureAwait(false);

        await services.GetRequiredService<PublishContentPageHandler>()
            .HandleAsync(new PublishContentPageCommand(tenantId, new ContentPageId(page.Id)), ct)
            .ConfigureAwait(false);
    }

    private static async Task SeedFounderBioPageAsync(IServiceProvider services, PlatformActorId hostActorId, CancellationToken ct)
    {
        if (await services.GetRequiredService<IPlatformContentPageRepository>()
                .SlugExistsAsync(hostActorId, FlowOS.Modules.ContentHub.Domain.ValueObjects.Slug.Create("pro-zasnovnytsyu"), ct).ConfigureAwait(false))
            return;

        var created = await services.GetRequiredService<CreatePlatformContentPageHandler>()
            .HandleAsync(new CreatePlatformContentPageCommand(hostActorId, "pro-zasnovnytsyu", "Про засновницю"), ct)
            .ConfigureAwait(false);

        IReadOnlyList<ContentBlockRequest> blocks =
        [
            Heading(1, HostName, level: 1),
            RichText(2,
                "Лікар-кардіолог з понад 10-річним клінічним досвідом та сертифікований викладач йоги " +
                "(RYT 100)."),
            Heading(3, "Медична освіта", level: 3),
            RichText(4,
                "Ужгородський національний університет, медичний факультет, спеціальність «Лікувальна " +
                "справа» (2004–2010). Інтернатура за спеціальністю «Внутрішні хвороби», Інститут " +
                "геронтології ім. Д.Ф. Чеботарьова НМАПО імені П.Л. Шупика (2010–2012). Професійна " +
                "підготовка за спеціальністю «Кардіологія», Інститут кардіології ім. М.Д. Стражеска " +
                "НМАПО імені П.Л. Шупика (2012)."),
            Heading(5, "Клінічний досвід", level: 3),
            RichText(6,
                "З 2012 року працювала лікарем-кардіологом і терапевтом: у Клінічній лікарні №15 " +
                "Подільського району м. Києва (2012–2019), медичному центрі K.Medical Group (2012–2015) " +
                "та медичному центрі «Медельвейс» (2020–2024)."),
            Heading(7, "Йога", level: 3),
            RichText(8,
                "Особисту практику розпочала у 2018 році. Протягом 2018–2020 років навчалася у школі " +
                "йоги Тетяни Кунянської — принципи класичної йоги, безпечна побудова практики, робота з " +
                "тілом. У 2024 році закінчила курс підготовки викладачів йоги у школі «Sense» Олени " +
                "Бакай (міжнародна сертифікація RYT 100), у 2025 — семінар «Біомеханіка асан у йозі» " +
                "(ISHVARA YOGA). Викладала у студії YogaLifeStyle (2024), з серпня 2024 року — у " +
                "просторі Vseredyni.\n\n" +
                "Поєднання медичної освіти, багаторічного клінічного досвіду та підготовки викладача " +
                "йоги дозволяє будувати заняття на основі анатомії, фізіології та біомеханіки — безпечно " +
                "і з увагою до кожної людини."),
        ];

        await services.GetRequiredService<UpdatePlatformContentPageHandler>()
            .HandleAsync(new UpdatePlatformContentPageCommand(
                hostActorId, new ContentPageId(created.Id), "Про засновницю", blocks,
                MetaTitle: null, MetaDescription: null, OgImageUrl: null), ct)
            .ConfigureAwait(false);

        await services.GetRequiredService<PublishPlatformContentPageHandler>()
            .HandleAsync(new PublishPlatformContentPageCommand(hostActorId, new ContentPageId(created.Id)), ct)
            .ConfigureAwait(false);
    }

    private static ContentBlockRequest Heading(int order, string text, int level) =>
        new("Heading", order, text, level, null, null, null, null, null, null, null, null, null);

    private static ContentBlockRequest RichText(int order, string markdown) =>
        new("RichText", order, null, null, markdown, null, null, null, null, null, null, null, null);

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Reference seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
