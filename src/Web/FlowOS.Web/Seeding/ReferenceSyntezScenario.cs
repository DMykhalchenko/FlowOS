// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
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
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Seeding;

// #2819 — the REFERENCE («эталон») seed profile for staging: a single, deliberately authored host studio
// «Синтез», run by its founder (flowos-syntez@flowos.org), teaching Хатха-йогу. #3356 — no
// schedule is seeded: the owner ruling is that the reference studio's schedule is added by hand on staging,
// not pre-baked, so this scenario stops at tenant/host/hall/instructor. It provisions ONLY through
// application command handlers / domain factories (never raw SQL, ADR-0007).
//
// #4328 — WHAT the studio is now lives in `SyntezStudioFacts` and is applied by `SyntezStudioComposition`,
// shared with the production provisioner: the address is one address, and a second copy of it here is a
// second thing to forget to correct. What stays in this file is exactly what is FIXTURE about it — a host
// account with a hard-coded password, a demo portrait, a demo hall photo — none of which may ever reach a
// real studio. Splitting on that line is what makes the shared half safe to run on production at all.
//
// Tenant/host/instructor CREATION is idempotent by early-return only — it never re-creates on an existing
// tenant. Everything the composition has an opinion about is topped up on every run, existing tenant or
// not, so a fact corrected later actually reaches the tenant that has sat on staging for months instead of
// silently doing nothing (#3653/#3721/#3724, the same shape three times). Two facts stay create-only with
// no top-up, deliberately: the host/instructor DISPLAY NAME (no rename command exists for either
// aggregate) and the hall's CAPACITY (a required int with no "unset" state, so a top-up could not tell the
// seed's value from a resize the host made in /admin and would silently revert her).
internal sealed class ReferenceSyntezScenario : ISeedScenario
{
    private const string Password = "Syntez!Ref#2026";
    internal const string HostEmail = "flowos-syntez@flowos.org";

    public string Name => "reference-syntez";

    // #5353 — ReferenceTenantOptions.Required throws BY DESIGN when this deployment's staging compose
    // never forwarded Studios:ReferenceTenant, but SeedRunner's default catch logged that at Error and
    // moved on, so the stand came up green with an incomplete reference studio and the only trace was a
    // log line nobody reads on staging (no Loki/alerting there — see rules.yaml). This scenario is the
    // one the "reference" profile exists to deliver, so its own failure means the profile failed, not
    // that one fixture among many did.
    public bool FailFast => true;

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        var existingTenant = await tenantRepository
            .FindBySlugAsync(SyntezStudioFacts.Slug, cancellationToken).ConfigureAwait(false)
            ?? await AdoptLegacySlugAsync(tenantRepository, cancellationToken).ConfigureAwait(false);

        TenantId tenantId;
        PlatformActorId hostActorId;
        if (existingTenant is null)
        {
            (tenantId, hostActorId) = await ProvisionIdentityAsync(services, tenantRepository, cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            tenantId = existingTenant.Id;
            var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
            var host = await userManager.FindByEmailAsync(HostEmail).ConfigureAwait(false)
                ?? throw new InvalidOperationException(
                    $"reference-syntez seed: tenant '{SyntezStudioFacts.Slug}' exists but host user "
                  + $"'{HostEmail}' is missing");
            hostActorId = new PlatformActorId(host.Id);
        }

        await SyntezStudioComposition
            .ApplyAsync(services, tenantId, hostActorId, HallPhotoFactory(services, tenantId), cancellationToken)
            .ConfigureAwait(false);

        await TopUpHostAvatarAsync(services, hostActorId, cancellationToken).ConfigureAwait(false);
    }

    // A DEMO hall photo, cycled across the seeded studios — staging only, and the reason the composition
    // takes a factory instead of a URL: it is invoked only when the hall has no photo, so a re-run does not
    // strand a fresh orphan blob on every boot.
    private static Func<CancellationToken, Task<string?>> HallPhotoFactory(IServiceProvider services, TenantId tenantId)
        => async ct =>
        {
            if (SeedImages.Read(SeedImages.HallPhotos[0]) is not { } image)
                return null;

            // #3328 — a URL, not a bare media key: Hall.PhotoUrl is rendered raw into an img src.
            // PublicTenant, not Tenant (#4113): the hall photo is on the anonymous public booking page.
            // Kept as one named assignment rather than a bare `return`, so SeedMediaUrlShapeGuardTests can
            // still SEE this call site — it reads an assignment to a photo-shaped name, and a return
            // statement is invisible to it. The guard caught its own blinding when this moved.
            var hallPhotoUrl = $"/media/{(await services.GetRequiredService<MediaUploadService>()
                .UploadAsync(image, MediaScope.ForPublicTenant(tenantId), ct).ConfigureAwait(false)).Key}";
            return hallPhotoUrl;
        };

    // #3724 — the host's portrait. Fill-if-missing: a host who has set their own avatar keeps it. Staging
    // only, like the hall photo above: this is a stock portrait, and captioning one with a real teacher's
    // name on a live public page is worse than an empty slot.
    private static async Task TopUpHostAvatarAsync(
        IServiceProvider services, PlatformActorId hostActorId, CancellationToken cancellationToken)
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

    /// <summary>
    /// #3898 — the tenant was seeded as <c>sintez</c> and carried that slug for months. The const alone is
    /// not the fix: <c>SeedAsync</c> keys off <c>FindBySlugAsync</c>, so a renamed const against an
    /// un-renamed database reads as "the reference tenant does not exist yet" and walks into
    /// <c>ProvisionIdentityAsync</c>, which commits a SECOND «Синтез» tenant and only then fails creating a
    /// host user whose email is already taken — leaving a boot that cannot succeed again. So the rename is
    /// applied through the aggregate (ADR-0007), and every database still on the old slug converges on the
    /// next run. Returns <c>null</c> when this database never had one — the ordinary fresh-database path,
    /// not a failure. Removable once no reachable database is on <c>sintez</c>.
    /// </summary>
    public static async Task<Tenant?> AdoptLegacySlugAsync(
        ITenantRepository tenantRepository, CancellationToken cancellationToken)
    {
        var legacy = await tenantRepository
            .FindBySlugAsync(SyntezStudioFacts.LegacySlug, cancellationToken).ConfigureAwait(false);

        // Only THIS studio's slug is the platform's to correct. A tenant someone else created on that name
        // is left alone — the seed then provisions its own `syntez` as it would on a fresh database, rather
        // than silently rewriting a stranger's public address (and every link pointing at it).
        if (legacy is null || legacy.Name != SyntezStudioFacts.TenantName)
            return null;

        legacy.ChangeSlug(SyntezStudioFacts.Slug);
        await tenantRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return legacy;
    }

    private static async Task<(TenantId TenantId, PlatformActorId HostActorId)> ProvisionIdentityAsync(
        IServiceProvider services, ITenantRepository tenantRepository, CancellationToken cancellationToken)
    {
        var tenantId = TenantId.New();
        await tenantRepository
            .AddAsync(Tenant.Create(tenantId, SyntezStudioFacts.TenantName, SyntezStudioFacts.Slug), cancellationToken)
            .ConfigureAwait(false);
        await tenantRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The studio settings, booking gate, hall fields, disciplines, logo and content pages are NOT set
        // here — the composition applies them on every run, so they reach a tenant that already exists too
        // (#3721). Setting them here as well would work on a fresh database and hide that this branch is
        // the rare one.

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(HostEmail), tenantId, HostEmail);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, Password).ConfigureAwait(false), "syntez host");
        var hostActorId = new PlatformActorId(host.Id);

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Teacher).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        // The host's real name goes on the practitioner profile AND the linked studio instructor — the
        // account itself carries no name field (only the email / login). Create-only: neither aggregate
        // exposes a rename, so there is no top-up to write. Sourced from ReferenceTenantOptions (#4871),
        // never a literal here.
        var hostName = ReferenceTenantOptions.Required(
            services.GetRequiredService<IOptions<ReferenceTenantOptions>>().Value.HostName, "HostName");

        var profileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(hostActorId, hostName), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profileDto.Id), "Hatha", "Yoga"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(profileDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(hostActorId), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivateHostFacetForEventHandler>()
            .HandleAsync(new ActivateHostFacetForEventCommand(hostActorId, Location: null), cancellationToken)
            .ConfigureAwait(false);

        // Capacity is the one hall field set here and never topped up (see the class-level comment).
        await services.GetRequiredService<CreateHallHandler>()
            .HandleAsync(
                new CreateHallCommand(
                    tenantId, SyntezStudioFacts.HallName, SyntezStudioFacts.HallCapacity,
                    Equipment: null, PhotoUrl: null),
                cancellationToken)
            .ConfigureAwait(false);

        var instructorDto = await services.GetRequiredService<CreateStudioInstructorHandler>()
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, hostName), cancellationToken)
            .ConfigureAwait(false);
        var instructorId = new StudioInstructorId(instructorDto.Id);
        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(new LinkInstructorActorCommand(tenantId, instructorId, hostActorId), cancellationToken)
            .ConfigureAwait(false);

        return (tenantId, hostActorId);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Reference seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
