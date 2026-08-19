// SPDX-License-Identifier: Apache-2.0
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
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #2819 — the REFERENCE («эталон») seed profile for staging at this stage: a single, deliberately
// authored host studio «Синтез», run by Маргарита Михальченко (flowos-syntez@flowos.org), teaching
// Хатха-йога. #3356 — no schedule is seeded: the owner ruling is that the reference studio's schedule
// is added by hand on staging, not pre-baked, so this scenario stops at tenant/host/hall/instructor.
// Like DemoStudiosWithScheduleScenario it provisions ONLY through application command handlers /
// domain factories (never raw SQL, ADR-0007). Tenant/host/hall/instructor CREATION is idempotent by
// early-return only — it never re-creates on an existing tenant. Everything the seed still has an
// opinion about after that (studio settings, booking gate, content pages, and — #3724 — the hall's
// equipment/photo/disciplines, the tenant's disciplines-welcomed, and the host's avatar) is topped up
// on every run, existing tenant or not, so a fact corrected here later actually reaches the tenant
// that has sat on staging for months instead of silently doing nothing (#3653/#3721, the same shape
// twice). Two facts stay create-only with no top-up, deliberately: the host/instructor DISPLAY NAME
// (no rename command exists for either aggregate — adding one is out of this task's scope) and the
// hall's CAPACITY (a required, always-populated int with no "unset" state to distinguish "still the
// seed's own value" from "a host resized it in /admin" — an automatic top-up could not tell those
// apart, and guessing wrong would silently revert an owner's edit, exactly what #3721 exists to
// prevent for the nullable fields). A confirmed correction to either needs a deliberate one-off fix
// on staging, not a seed rewrite.
//
// #3724's own open question, answered: no runtime GUARD was added against a future fact landing back
// in create-only ProvisionIdentityAsync with no matching top-up (#3653 happened once, #3721 happened
// again in the same file). Decided against one here — the smallest form available, a unit test
// asserting ProvisionIdentityAsync's own source has no command call absent from a TopUp*Async method,
// is a string/reflection check on this file's own shape, brittle to any refactor of this scenario and
// worth adding only once a second reference scenario exists to generalise it against. Recorded as a
// decision, not a silent omission — a future occurrence of the same shape is the signal to build it.
internal sealed class ReferenceSyntezScenario : ISeedScenario
{
    private const string Password = "Syntez!Ref#2026";
    private const string HostEmail = "flowos-syntez@flowos.org";
    private const string HostName = "Маргарита Михальченко";
    private const string TenantName = "Синтез";
    private const string Slug = "syntez";

    // #3898 — this tenant was seeded as `sintez` and has carried that slug on staging for months. The
    // const alone is not the fix: `SeedAsync` keys off `FindBySlugAsync(Slug)`, so a renamed const against
    // an un-renamed database reads as "the reference tenant does not exist yet" and walks into
    // `ProvisionIdentityAsync`, which commits a SECOND «Синтез» tenant and only then fails creating a host
    // user whose email is already taken — leaving a boot that cannot succeed again. So the rename is
    // applied here, through the aggregate (ADR-0007: seeding never reaches for SQL), and every database
    // that still carries the old slug converges on the next run — staging included, with no hand-written
    // UPDATE. Removable once no reachable database is on `sintez`.
    private const string LegacySlug = "sintez";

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

    private const string HallName = "Головний зал";
    private const int HallCapacity = 12;
    private const string HallEquipment = "Килимки · чаша · дошка з цвяхами · чайна церемонія";
    private static readonly string[] HallDisciplinesWelcomed = ["Hatha"];

    public string Name => "reference-syntez";

    // #3653 — the identity half (tenant/host/hall/instructor) is provisioned once and never revisited:
    // re-running it against an existing tenant would recreate the host user and throw. The content-page
    // half is provisioned separately and is safe to top up on every run, existing tenant or not — so a
    // page added to this scenario later actually shows up on staging (where `syntez` already exists)
    // instead of only ever taking effect on a fresh database at release time (syntez-rnd, #3653 comment).
    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        var existingTenant = await tenantRepository.FindBySlugAsync(Slug, cancellationToken).ConfigureAwait(false)
            ?? await AdoptLegacySlugAsync(tenantRepository, cancellationToken).ConfigureAwait(false);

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
        await TopUpHallAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await TopUpPlaceDisciplinesAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await TopUpHostAvatarAsync(services, hostActorId, cancellationToken).ConfigureAwait(false);
        await TopUpLogoAsync(services, tenantRepository, tenantId, cancellationToken).ConfigureAwait(false);
        await SeedStudioAboutPageAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await SeedFounderBioPageAsync(services, hostActorId, cancellationToken).ConfigureAwait(false);
    }

    // #3721 — the studio settings are topped up on EVERY run, not only when the tenant is created.
    // They used to live inside ProvisionIdentityAsync, which `SeedAsync` calls only when the tenant is
    // absent: `syntez` has existed on staging for months, so the phone added by #3700 was deployed and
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

    // #3724 — equipment, photo and disciplines-welcomed used to be set only inside ProvisionIdentityAsync,
    // so a fact added to this seed after `syntez` already existed on staging never reached it (same shape
    // as #3721's phone). Capacity is deliberately NOT topped up here — see the class-level comment.
    private static async Task TopUpHallAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var halls = await services.GetRequiredService<IHallRepository>()
            .GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var hall = halls.SingleOrDefault(h => h.Name == HallName)
            ?? throw new InvalidOperationException(
                $"reference-syntez seed: tenant '{Slug}' is missing its hall '{HallName}' immediately after provisioning");

        var hallPhoto = hall.PhotoUrl;
        if (string.IsNullOrWhiteSpace(hallPhoto) && SeedImages.Read(SeedImages.HallPhotos[0]) is { } hallImage)
        {
            // #3328 — a URL, not a bare media key: Hall.PhotoUrl is rendered raw into an img src.
            // PublicTenant, not Tenant (#4113): the hall photo is rendered on the anonymous public
            // booking page.
            hallPhoto = $"/media/{(await services.GetRequiredService<MediaUploadService>()
                .UploadAsync(hallImage, MediaScope.ForPublicTenant(tenantId), cancellationToken).ConfigureAwait(false)).Key}";
        }

        if (HallTopUpFor(hall, hallPhoto) is not { } command)
            return;

        await services.GetRequiredService<UpdateHallHandler>()
            .HandleAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The top-up decision for the reference hall — <c>null</c> once every field this seed owns is
    /// filled. <paramref name="hallPhotoIfMissing"/> is precomputed by the caller (media upload is IO,
    /// not a pure decision) and is used only when the hall does not already have a photo. Public for the
    /// same reason as <see cref="StudioSettingsTopUpFor"/>.
    /// </summary>
    public static UpdateHallCommand? HallTopUpFor(Hall hall, string? hallPhotoIfMissing)
    {
        var equipment = FillIfMissing(hall.Equipment, HallEquipment);
        var photoUrl = string.IsNullOrWhiteSpace(hall.PhotoUrl) ? hallPhotoIfMissing : hall.PhotoUrl;
        var disciplinesWelcomed = hall.DisciplinesWelcomed.Count == 0
            ? (IReadOnlyList<string>)HallDisciplinesWelcomed
            : hall.DisciplinesWelcomed;

        if (equipment == hall.Equipment
            && photoUrl == hall.PhotoUrl
            && disciplinesWelcomed.SequenceEqual(hall.DisciplinesWelcomed))
        {
            return null;
        }

        return new UpdateHallCommand(hall.TenantId, hall.Id, hall.Name, hall.Capacity, equipment, photoUrl, disciplinesWelcomed);
    }

    // #3724 — mirrors TopUpHallAsync: the tenant-level disciplines-welcomed (#2866's admin gate) used to
    // be set only at provisioning. Full-replace command, so it only fires while the list is still empty —
    // a host who has declared anything here at all owns the list from then on.
    private static async Task TopUpPlaceDisciplinesAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var characteristics = await services.GetRequiredService<IPlaceCharacteristicsRepository>()
            .FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (characteristics is not null && characteristics.DisciplinesWelcomed.Count > 0)
            return;

        await services.GetRequiredService<SetDisciplinesWelcomedHandler>()
            .HandleAsync(new SetDisciplinesWelcomedCommand(tenantId, HallDisciplinesWelcomed, HostName), cancellationToken)
            .ConfigureAwait(false);
    }

    // #3724 — the host's portrait used to be uploaded only at provisioning, so it never reached a host
    // whose avatar was still empty on an already-existing tenant. Fill-if-missing: a host who has set
    // their own avatar keeps it.
    private static async Task TopUpHostAvatarAsync(IServiceProvider services, PlatformActorId hostActorId, CancellationToken cancellationToken)
    {
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var host = await userManager.FindByEmailAsync(HostEmail).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"reference-syntez seed: host user '{HostEmail}' is missing immediately after provisioning");

        if (!string.IsNullOrWhiteSpace(host.AvatarRef))
            return;

        if (SeedImages.Read(SeedImages.TeacherAvatars[0]) is not { } avatar)
            return;

        var avatarRef = await services.GetRequiredService<MediaUploadService>()
            .UploadAsync(avatar, MediaScope.ForPlatform(hostActorId), cancellationToken).ConfigureAwait(false);
        host.SetAvatar(avatarRef.Key);
        await userManager.UpdateAsync(host).ConfigureAwait(false);
    }

    // #4094 — the studio mark, specced by #4086, used to have no seed source at all: the two
    // founder-delivered assets lived only on her machine. Fill-if-missing, mirroring TopUpHostAvatarAsync
    // — a host who uploads their own mark via /admin/settings keeps it, this never overwrites.
    private static async Task TopUpLogoAsync(
        IServiceProvider services, ITenantRepository tenantRepository, TenantId tenantId, CancellationToken cancellationToken)
    {
        var tenant = await tenantRepository.FindAsync(tenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"reference-syntez seed: tenant '{Slug}' is missing immediately after provisioning");

        if (!string.IsNullOrWhiteSpace(tenant.LogoRef))
            return;

        if (SeedImages.Read(SeedImages.SyntezLogo) is not { } logo)
            return;

        // PublicTenant (#4109): the mark is rendered on the anonymous public studio page.
        var logoRef = await services.GetRequiredService<MediaUploadService>()
            .UploadAsync(logo, MediaScope.ForPublicTenant(tenantId), cancellationToken).ConfigureAwait(false);

        await services.GetRequiredService<SetTenantLogoHandler>()
            .HandleAsync(new SetTenantLogoCommand(tenantId, logoRef.Key), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// #3898 — see <c>LegacySlug</c>. Renames a tenant still carrying the old slug and returns it, or
    /// <c>null</c> when this database never had one — the ordinary fresh-database path, not a failure.
    /// Public for the same reason as <see cref="StudioSettingsTopUpFor"/>: it is the decision this fix
    /// is, and the seed as a whole is only reachable through a booted application.
    /// </summary>
    public static async Task<Tenant?> AdoptLegacySlugAsync(
        ITenantRepository tenantRepository, CancellationToken cancellationToken)
    {
        var legacy = await tenantRepository.FindBySlugAsync(LegacySlug, cancellationToken).ConfigureAwait(false);

        // Only THIS studio's slug is the platform's to correct. A tenant someone else created on that
        // name is left alone — the seed then provisions its own `syntez` as it would on a fresh database,
        // rather than silently rewriting a stranger's public address (and every link pointing at it).
        if (legacy is null || legacy.Name != TenantName)
            return null;

        legacy.ChangeSlug(Slug);
        await tenantRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return legacy;
    }

    private static async Task<(TenantId TenantId, PlatformActorId HostActorId)> ProvisionIdentityAsync(
        IServiceProvider services, ITenantRepository tenantRepository, CancellationToken cancellationToken)
    {
        var tenantId = TenantId.New();
        await tenantRepository.AddAsync(Tenant.Create(tenantId, TenantName, Slug), cancellationToken).ConfigureAwait(false);
        await tenantRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The studio settings (address, phone, time zone) are NOT set here — `TopUpStudioSettingsAsync`
        // applies them on every run, so they reach a tenant that already exists too (#3721). Setting them
        // here as well would work on a fresh database and hide that this branch is the rare one.

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreateTenantUser(HostEmail, tenantId);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, Password).ConfigureAwait(false), "syntez host");
        var hostActorId = new PlatformActorId(host.Id);

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Teacher).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        // «Маргарита Михальченко» goes on the practitioner profile AND the linked studio instructor —
        // the account itself carries no name field (only the email / login). #3724 — deliberately
        // create-only, unlike everything else provisioned below: neither PractitionerProfile nor
        // StudioInstructor exposes a rename, so there is no top-up to write (see class-level comment).
        var profileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(hostActorId, HostName), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profileDto.Id), "Hatha", "Yoga"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(profileDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        // Host avatar is NOT uploaded here — `TopUpHostAvatarAsync` fills it on every run, fresh tenant or
        // not (#3724), same discipline as the studio settings below.

        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(hostActorId), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivateHostFacetForEventHandler>()
            .HandleAsync(new ActivateHostFacetForEventCommand(hostActorId, Location: null), cancellationToken)
            .ConfigureAwait(false);

        // Capacity is the one field this seed still sets here and never tops up (see class-level comment
        // — no safe "unset" state for a required int). Equipment/photo/disciplines-welcomed are NOT set
        // here — `TopUpHallAsync` fills them on every run, fresh tenant or not (#3724).
        await services.GetRequiredService<CreateHallHandler>()
            .HandleAsync(new CreateHallCommand(tenantId, HallName, HallCapacity, Equipment: null, PhotoUrl: null), cancellationToken)
            .ConfigureAwait(false);

        // #2866 — the admin disciplines gate reads the TENANT-level place_characteristics
        // (GetDisciplinesWelcomedAsync), not the hall's own DisciplinesWelcomed. Without this the эталон
        // host — the whole point of the reference profile — is redirected to the onboarding gate on every
        // /admin/* route. NOT set here — `TopUpPlaceDisciplinesAsync` fills it on every run (#3724).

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
    // /pages/syntez/{slug}) and the founder bio (actor-owned, portable, /p/{actor-slug}/pages/{slug}).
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
