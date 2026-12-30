// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Media;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #6764 — the accounts the post-September scenarios share: a teacher with a face and a gallery, a studio
// host, a student. Written once because the five scenarios that need them would otherwise carry five
// copies of the same forty lines, and the avatar half is exactly the part that drifted between the
// existing ones (#2681).
internal static class DemoPeople
{
    internal const string Password = "Demo!People#2026";

    private const int DrainBatchSize = 100;
    private const int MaxDrainRounds = 50;
    private const int MaxClaimWaits = 25;
    private static readonly TimeSpan ClaimWait = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan ProjectionTimeout = TimeSpan.FromSeconds(30);

    internal readonly record struct Practitioner(PlatformActorId ActorId, PractitionerProfileId ProfileId);

    // PhoneNumberConfirmed is set on purpose. #5137 holds an account whose phone is unconfirmed on the security
    // settings until the number is bound through the platform bot — impossible for a seeded +999… number, so
    // without it no seeded account can sign in on a stand where the bot is configured (staging). The
    // synthetic range is what makes it safe to assert: it is unassigned, so it names no person.
    //
    // A teacher is a PERSON, not a studio's member: with no hostTenantId the account is platform-scoped
    // (no TenantId), which is what lets one practitioner collaborate with, or rent from, a studio they
    // do not belong to. A hostTenantId makes the account that studio's own host.
    internal static async Task<Practitioner> CreatePractitionerAsync(
        IServiceProvider services,
        string email,
        string displayName,
        IReadOnlyList<string> disciplines,
        TenantId? hostTenantId,
        string? avatarFile,
        IReadOnlyList<string> galleryFiles,
        CancellationToken cancellationToken)
    {
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var user = hostTenantId is { } tenantId
            ? FlowOSUser.CreateTenantUser(SeedPhones.For(email), tenantId, email)
            : FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        user.PhoneNumberConfirmed = SeedPhones.IsSynthetic(user.PhoneNumber);
        ThrowIfFailed(await userManager.CreateAsync(user, Password).ConfigureAwait(false), email);
        var actorId = new PlatformActorId(user.Id);

        await EnsureRoleAsync(roleManager, userManager, user, FlowOSRoles.Teacher).ConfigureAwait(false);
        if (hostTenantId is not null)
            await EnsureRoleAsync(roleManager, userManager, user, FlowOSRoles.Host).ConfigureAwait(false);

        var profileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(actorId, displayName), cancellationToken)
            .ConfigureAwait(false);
        var profileId = new PractitionerProfileId(profileDto.Id);

        var addDiscipline = services.GetRequiredService<AddDisciplineHandler>();
        foreach (var discipline in disciplines)
            await addDiscipline.HandleAsync(new AddDisciplineCommand(profileId, discipline, "Yoga"), cancellationToken)
                .ConfigureAwait(false);

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(profileId), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(actorId), cancellationToken)
            .ConfigureAwait(false);

        if (hostTenantId is not null)
            await services.GetRequiredService<ActivateHostFacetForEventHandler>()
                .HandleAsync(new ActivateHostFacetForEventCommand(actorId, Location: null), cancellationToken)
                .ConfigureAwait(false);

        await SetAvatarAsync(services, user, actorId, avatarFile, cancellationToken).ConfigureAwait(false);

        var uploads = services.GetRequiredService<MediaUploadService>();
        var addGalleryItem = services.GetRequiredService<AddGalleryItemHandler>();
        foreach (var file in galleryFiles)
        {
            if (SeedImages.Read(file) is not { } image)
                continue;
            var mediaRef = await uploads.UploadAsync(image, MediaScope.ForPlatform(actorId), cancellationToken)
                .ConfigureAwait(false);
            await addGalleryItem.HandleAsync(new AddGalleryItemCommand(actorId, mediaRef), cancellationToken)
                .ConfigureAwait(false);
        }

        return new Practitioner(actorId, profileId);
    }

    internal static async Task<PlatformActorId> CreateStudentAsync(
        IServiceProvider services,
        string email,
        string displayName,
        string? avatarFile,
        CancellationToken cancellationToken)
    {
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        user.PhoneNumberConfirmed = SeedPhones.IsSynthetic(user.PhoneNumber);
        ThrowIfFailed(await userManager.CreateAsync(user, Password).ConfigureAwait(false), email);
        var actorId = new PlatformActorId(user.Id);

        await services.GetRequiredService<ProvisionStudentProfileHandler>()
            .HandleAsync(new ProvisionStudentProfileCommand(actorId, displayName), cancellationToken)
            .ConfigureAwait(false);

        await SetAvatarAsync(services, user, actorId, avatarFile, cancellationToken).ConfigureAwait(false);
        return actorId;
    }

    // A class cover is rendered on the anonymous public booking page, so it is stored under the PUBLIC
    // tenant scope and carried as a URL, never a bare key — the same contract Hall.PhotoUrl has (#3328,
    // #4113). Null when the asset is absent, so a deploy without the photos seeds a class with no cover.
    internal static async Task<string?> UploadCoverAsync(
        IServiceProvider services, TenantId tenantId, string file, CancellationToken cancellationToken)
    {
        if (SeedImages.Read(file) is not { } image)
            return null;
        var reference = await services.GetRequiredService<MediaUploadService>()
            .UploadAsync(image, MediaScope.ForPublicTenant(tenantId), cancellationToken).ConfigureAwait(false);
        return $"/media/{reference.Key}";
    }

    internal readonly record struct Place(string City, string Street, double Latitude, double Longitude);

    // City centres, with an arbitrary house number: the coordinates are public geography, the number names no
    // real business.
    internal static readonly Place Kyiv = new("Київ", "вул. Хрещатик, 22", 50.4501, 30.5234);
    internal static readonly Place KyivPodil = new("Київ", "вул. Сагайдачного, 12", 50.4659, 30.5155);
    internal static readonly Place Lviv = new("Львів", "пл. Ринок, 10", 49.8397, 24.0297);
    internal static readonly Place Odesa = new("Одеса", "вул. Дерибасівська, 14", 46.4825, 30.7233);

    // A studio's address. The public directory offers a city in its filter only for a listable studio that HAS
    // one (GetListableLocalitiesAsync), so a studio provisioned without it adds no option, no city on its card
    // and no place on a map — found on staging, where the filter listed only Київ (#6805). Only when the
    // studio has none: UpdateStudioSettings replaces the whole settings record, and an address someone typed
    // by hand is theirs. Safe on every boot, which is how an already-seeded database gets it.
    internal static async Task EnsureStudioAddressAsync(
        IServiceProvider services, string slug, Place place, CancellationToken cancellationToken)
    {
        var tenant = await services.GetRequiredService<ITenantRepository>().FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
        if (tenant is null || !string.IsNullOrWhiteSpace(tenant.AddressLocality))
            return;

        await services.GetRequiredService<UpdateStudioSettingsHandler>()
            .HandleAsync(new UpdateStudioSettingsCommand(
                new TenantId(tenant.Id.Value), Actor: "seed", StreetAddress: place.Street, AddressLocality: place.City,
                Telephone: null, GoogleBusinessProfileUrl: null, TimeZoneId: tenant.TimeZoneId,
                Coordinates: GeoCoordinates.Create(place.Latitude, place.Longitude)), cancellationToken)
            .ConfigureAwait(false);
    }

    // A studio's own host belongs on its roster. The public studio page lists the StudioInstructor rows, and a
    // studio whose host has none reads «Викладачів ще не опубліковано» however many teachers collaborate with
    // or rent from it (found walking the first staging deploy of #6764). Idempotent and safe to call on every
    // boot, which is how an already-seeded database gets the row: the scenarios' create-once guard would
    // otherwise never revisit it. The face is given only if the host has none, so a hand-set avatar stays.
    internal static async Task<StudioInstructorId?> EnsureHostOnRosterAsync(
        IServiceProvider services, TenantId tenantId, string hostEmail, string? avatarFile, CancellationToken cancellationToken)
    {
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        if (await userManager.FindByEmailAsync(hostEmail).ConfigureAwait(false) is not { } host)
            return null;
        var actorId = new PlatformActorId(host.Id);

        var linked = await services.GetRequiredService<IStudioInstructorRepository>()
            .GetByLinkedActorIdsAsync([actorId], cancellationToken).ConfigureAwait(false);
        var existing = linked.FirstOrDefault(i => i.TenantId == tenantId);
        StudioInstructorId? instructorId = existing?.Id;
        if (existing is null)
        {
            var profile = await services.GetRequiredService<IPractitionerProfileRepository>()
                .FindByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
            var instructor = await services.GetRequiredService<CreateStudioInstructorHandler>()
                .HandleAsync(new CreateStudioInstructorCommand(tenantId, profile?.DisplayName ?? hostEmail), cancellationToken)
                .ConfigureAwait(false);
            instructorId = new StudioInstructorId(instructor.Id);
            await services.GetRequiredService<LinkInstructorActorHandler>()
                .HandleAsync(new LinkInstructorActorCommand(tenantId, instructorId.Value, actorId), cancellationToken)
                .ConfigureAwait(false);
        }

        if (host.AvatarRef is null)
            await SetAvatarAsync(services, host, actorId, avatarFile, cancellationToken).ConfigureAwait(false);
        return instructorId;
    }

    internal readonly record struct ClassSpec(int DayOffset, int HourLocal, string Title, string Discipline, int Capacity, string CoverFile);

    // A studio's own upcoming classes, topped up on EVERY boot: a class absent at its start instant is
    // created, so an already-seeded database gets them and they never age out — the bookable stand's own
    // rule (#3667), which exists because a stand that "cannot age" is the only kind a walk-through weeks
    // later can use. Free classes on purpose: a paid one needs a connected payment provider the studio
    // does not have. Taught by the studio's host, whose roster row EnsureHostOnRosterAsync returns.
    internal static async Task TopUpStudioClassesAsync(
        IServiceProvider services, TenantId tenantId, StudioInstructorId? instructor, IReadOnlyList<ClassSpec> specs,
        CancellationToken cancellationToken)
    {
        var studioTime = services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>();
        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        var create = services.GetRequiredService<CreateScheduleSlotHandler>();
        var today = studioTime.Today;

        if (instructor is { } leader)
            await EnsureLeaderTeachesAsync(services, tenantId, leader, specs, cancellationToken).ConfigureAwait(false);

        foreach (var spec in specs)
        {
            var startUtc = studioTime.StartOfDay(today.AddDays(spec.DayOffset)).AddHours(spec.HourLocal);
            var existing = await slots.GetInWindowAsync(tenantId, startUtc, startUtc.AddMinutes(1), cancellationToken)
                .ConfigureAwait(false);
            if (existing.Count > 0)
                continue;

            await create.HandleAsync(new CreateScheduleSlotCommand(
                    tenantId, spec.Title, startUtc, startUtc.AddHours(1), spec.Capacity, spec.Discipline,
                    InstructorId: instructor,
                    CoverImageUrl: await UploadCoverAsync(services, tenantId, spec.CoverFile, cancellationToken).ConfigureAwait(false)),
                cancellationToken).ConfigureAwait(false);
        }
    }

    // #13819 — a studio seeded before #13243 has a host who teaches only part of what its classes are, and a class
    // takes its discipline from its leader's own list: the list is completed before a class is created.
    private static async Task EnsureLeaderTeachesAsync(
        IServiceProvider services, TenantId tenantId, StudioInstructorId leader, IReadOnlyList<ClassSpec> specs,
        CancellationToken cancellationToken)
    {
        var onRoster = await services.GetRequiredService<IStudioInstructorRepository>()
            .FindAsync(leader, tenantId, cancellationToken).ConfigureAwait(false);
        if (onRoster?.LinkedActorId is not { } actor)
            return;
        if (await services.GetRequiredService<IPractitionerProfileRepository>()
                .FindByActorAsync(actor, cancellationToken).ConfigureAwait(false) is not { } profile)
            return;

        var missing = specs.Select(s => s.Discipline).Distinct()
            .Where(name => !profile.Disciplines.Any(own => string.Equals(own.Name, name, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        var add = services.GetRequiredService<AddDisciplineHandler>();
        foreach (var name in missing)
            await add.HandleAsync(new AddDisciplineCommand(profile.Id, name, "Yoga"), cancellationToken).ConfigureAwait(false);
    }

    // The outbox's newest sequence number NOW, taken before a scenario creates anything. Handed back to
    // DrainOutboxAsync so the seed delivers only the events it raised itself.
    internal static async Task<long> OutboxWatermarkAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var log = services.GetRequiredService<OutboxDbContext>();
        return await log.Messages.Select(m => (long?)m.Sequence).MaxAsync(cancellationToken).ConfigureAwait(false) ?? 0;
    }

    // Delivers the events a step just raised (a lease activating, a class being created) so their
    // projections exist before the next step reads them. Without it the seed would race the background
    // drain — which has not started yet, the seed runs before the host does — and a class created before
    // the grant projection exists is owned by nobody in particular and raises no rent.
    //
    // Only rows NEWER than the watermark are delivered. The whole table is not this seed's to drain: an
    // older row whose handler fails while the host is still starting would spend its five attempts inside
    // this loop (MarkFailed has no backoff) and be dead for good, and on staging those rows are other
    // people's. The loop asks the log whether this seed's rows are pending rather than trusting
    // DrainAsync's return value — that counts only rows a subscriber handled, so a batch of events nobody
    // subscribes to returns 0 with the wanted row still behind it. It stops when a round makes no
    // progress, which is also what bounds a row of the seed's own whose handler keeps failing.
    internal static async Task DrainOutboxAsync(
        IServiceProvider services, long afterSequence, CancellationToken cancellationToken)
    {
        var drainer = services.GetRequiredService<OutboxDrainer>();
        var log = services.GetRequiredService<OutboxDbContext>();

        async Task<(int Count, int Attempts)> PendingAsync()
        {
            var rows = await log.Messages
                .Where(m => m.Sequence > afterSequence && m.HandledAtUtc == null && m.Attempts < OutboxDrainer.MaxAttempts)
                .Select(m => m.Attempts)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            return (rows.Count, rows.Sum());
        }

        var pending = await PendingAsync().ConfigureAwait(false);
        var waits = 0;
        for (var round = 0; round < MaxDrainRounds && pending.Count > 0; round++)
        {
            await drainer.DrainAsync(DrainBatchSize, cancellationToken, afterSequence).ConfigureAwait(false);
            log.ChangeTracker.Clear();
            var remaining = await PendingAsync().ConfigureAwait(false);
            if (remaining.Count >= pending.Count)
            {
                // #7756 — a round with no progress is one of two things. If a handler FAILED, its row's Attempts went
                // up and this loop must stop, as it always did (the five attempts are not this seed's to spend). If no
                // Attempts moved, nobody tried: the rows are CLAIMED by another drain (the worker holds them
                // FOR UPDATE SKIP LOCKED), so «done» would be a lie — the seed would go on before the projection it
                // waits for exists. Wait a moment and ask again, a bounded number of times.
                if (remaining.Attempts != pending.Attempts || ++waits > MaxClaimWaits)
                    return;

                await Task.Delay(ClaimWait, cancellationToken).ConfigureAwait(false);
                pending = await PendingAsync().ConfigureAwait(false);
                continue;
            }

            pending = remaining;
        }
    }

    // What is still unhandled after the watermark, for a failure message: the event type, how many attempts, and the last error (cut short) of each row.
    internal static async Task<string> DescribeUnhandledOutboxAsync(IServiceProvider services, long afterSequence, CancellationToken cancellationToken)
    {
        var log = services.GetRequiredService<OutboxDbContext>();
        var rows = await log.Messages
            .Where(m => m.Sequence > afterSequence && m.HandledAtUtc == null)
            .OrderBy(m => m.Sequence)
            .Select(m => new { m.EventType, m.Attempts, m.LastError })
            .Take(10)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Count == 0
            ? "none"
            : string.Join("; ", rows.Select(r => $"{r.EventType.Split('.')[^1]} attempts={r.Attempts} error={(r.LastError is { Length: > 160 } e ? e[..160] : r.LastError ?? "-")}"));
    }

    // DrainOutboxAsync returns once its own rows stop moving, which is not the same as a handler having finished: a row CLAIMED by the host's worker
    // is waited for only MaxClaimWaits x ClaimWait (5 s), and on a slow node (#8908: a 6-minute boot) the worker is still inside the handler when that
    // runs out. A step whose result a later read depends on states that result and waits for IT — read through a fresh scope, because the seed's own
    // context would answer from what it already tracks — and fails loud, naming what never arrived, rather than seeding a ledger that reads wrong.
    internal static async Task WaitForProjectionAsync(
        IServiceProvider services, Func<IServiceProvider, Task<bool>> arrived, string failureMessage, CancellationToken cancellationToken, TimeSpan? timeout = null,
        Func<IServiceProvider, Task<string>>? describeState = null)
    {
        var budget = timeout ?? ProjectionTimeout;
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            await using (var scope = services.CreateAsyncScope())
            {
                if (await arrived(scope.ServiceProvider).ConfigureAwait(false))
                    return;
            }

            if (elapsed.Elapsed >= budget)
            {
                // What the seed could see when it gave up: the next failure then names its own cause (#8908 was seen twice on CI and never locally).
                string state;
                try
                {
                    await using var inspect = services.CreateAsyncScope();
                    state = describeState is null ? string.Empty : " | " + await describeState(inspect.ServiceProvider).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    state = " | state unreadable: " + ex.GetType().Name;
                }

                throw new InvalidOperationException(failureMessage + state);
            }

            await Task.Delay(ClaimWait, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task SetAvatarAsync(
        IServiceProvider services,
        FlowOSUser user,
        PlatformActorId actorId,
        string? avatarFile,
        CancellationToken cancellationToken)
    {
        if (avatarFile is null || SeedImages.Read(avatarFile) is not { } avatar)
            return;

        var avatarRef = await services.GetRequiredService<MediaUploadService>()
            .UploadAsync(avatar, MediaScope.ForPlatform(actorId), cancellationToken).ConfigureAwait(false);
        user.SetAvatar(avatarRef.Key);
        ThrowIfFailed(
            await services.GetRequiredService<UserManager<FlowOSUser>>().UpdateAsync(user).ConfigureAwait(false),
            $"{user.Email} avatar");
    }

    private static async Task EnsureRoleAsync(
        RoleManager<FlowOSRole> roleManager, UserManager<FlowOSUser> userManager, FlowOSUser user, string role)
    {
        if (!await roleManager.RoleExistsAsync(role).ConfigureAwait(false))
            ThrowIfFailed(await roleManager.CreateAsync(new FlowOSRole(role)).ConfigureAwait(false), $"role {role}");
        ThrowIfFailed(await userManager.AddToRoleAsync(user, role).ConfigureAwait(false), $"{user.Email} role {role}");
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
