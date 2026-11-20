// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Platform;
using Microsoft.AspNetCore.Identity;
using FlowOS.Web.Studios;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #6764 — hoteling: a studio that lets teachers rent its hall by the class, and the three teachers who
// stand in the three places a lease can be seen from.
//   · renter 1 holds a live lease and has taught three classes in the hall, so the landlord's books show
//     a rent charge in each state — paid, waived, still owed;
//   · renter 2 has been offered a lease and has not answered;
//   · renter 3 held one and it ended.
// The charges are raised by the REAL path — a class created under a live grant (RentChargeOnScheduleCreated
// Handler) — rather than inserted, because the lease sheet lists «the classes its charges were raised
// for» (#6328) and a charge for a class nobody created would read as a broken row. That path runs through
// the outbox, which is why the seed drains it between the steps that depend on each other.
// Create-once for the tenant, leases and people; the live renter's UPCOMING classes are topped up on every
// boot (the bookable stand's own rule, #3667): dates relative to the seed instant age out, and a staging
// walk-through two weeks later must not find an empty schedule. Each top-up class raises a new rent charge
// by the same path, so the landlord's books keep a currently-owed row.
internal sealed class DemoHotelingScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-hoteling";
    private const long RatePerClassKopecks = 30_000;
    private const int ClassesPerRenter = 3;
    private const int UpcomingWindowDays = 30;

    public const string HostEmail = "hoteling.host@demo.flowos.ua";
    public const string ActiveRenterEmail = "renter.active@demo.flowos.ua";
    public const string ProposedRenterEmail = "renter.proposed@demo.flowos.ua";
    public const string EndedRenterEmail = "renter.ended@demo.flowos.ua";

    public string Name => "demo-hoteling";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        if (await tenants.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            var existingId = new TenantId(existing.Id.Value);
            await DemoPeople.EnsureStudioAddressAsync(services, TenantSlug, DemoPeople.Lviv, cancellationToken).ConfigureAwait(false);
            await DemoPeople.EnsureHostOnRosterAsync(services, existingId, HostEmail, SeedImages.TeacherAvatars[1], cancellationToken)
                .ConfigureAwait(false);
            await TopUpUpcomingClassesAsync(services, existingId, cancellationToken).ConfigureAwait(false);
            return;
        }

        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);
        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Hoteling Hall — Львів", TenantSlug, cancellationToken, ["Hatha", "Pilates", "Vinyasa"])
            .ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20261002) };
        await DemoPeople.CreatePractitionerAsync(
            services, HostEmail, faker.Name.FullName(), ["Hatha"], tenantId, avatarFile: null, galleryFiles: [], cancellationToken)
            .ConfigureAwait(false);

        await DemoPeople.EnsureStudioAddressAsync(services, TenantSlug, DemoPeople.Lviv, cancellationToken).ConfigureAwait(false);
        await DemoPeople.EnsureHostOnRosterAsync(services, tenantId, HostEmail, SeedImages.TeacherAvatars[1], cancellationToken)
            .ConfigureAwait(false);

        var now = SeedClock.Now(services);
        // Midnight UTC built explicitly: `.Date` on a DateTimeOffset hands back an unspecified-kind DateTime,
        // and converting that back stamps the HOST's offset on it, which Npgsql refuses to write.
        var today = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        // A lease can no longer START in the past (#6843, host_lease.window_in_past), so the two leases that
        // used to open yesterday / 60 days ago open today: «from today» is legal.
        var propose = services.GetRequiredService<ProposeHostLeaseHandler>();
        var accept = services.GetRequiredService<AcceptHostLeaseHandler>();

        var active = await CreateRenterAsync(services, faker, ActiveRenterEmail, 0, ["Hatha"], cancellationToken).ConfigureAwait(false);
        var activeLease = await propose
            .HandleAsync(new ProposeHostLeaseCommand(
                tenantId, active.ActorId, HallId: null, today, now.AddDays(120), RatePerClassKopecks), cancellationToken)
            .ConfigureAwait(false);
        await accept.HandleAsync(new AcceptHostLeaseCommand(tenantId, activeLease.Id, active.ActorId), cancellationToken)
            .ConfigureAwait(false);
        // The grant projection must exist before a class is created, or the class is not recognised as
        // the renter's and raises no rent.
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);

        await CreateUpcomingClassesAsync(
                services, tenantId, active.ActorId, NextClassStarts(today, latestUpcomingStart: null, ClassesPerRenter), cancellationToken)
            .ConfigureAwait(false);
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);

        // Charges now exist, oldest first: pay the first, forgive the second, leave the third owed.
        var charges = (await services.GetRequiredService<IRentChargeRepository>()
            .ListForLeaseAsync(tenantId, activeLease.Id, cancellationToken).ConfigureAwait(false))
            .OrderBy(c => c.RecordedAt).ToList();
        // Exactly the classes just created, or the scenario's point — paid, waived and owed side by side — is
        // missing and nothing else would say so: the tenant marker exists, so no later boot repairs it.
        if (charges.Count != ClassesPerRenter)
            throw new InvalidOperationException("seed.rent_charges_missing");

        await services.GetRequiredService<SettleRentChargeHandler>()
            .HandleAsync(new SettleRentChargeCommand(tenantId, charges[0].Id), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<WaiveRentChargeHandler>()
            .HandleAsync(new WaiveRentChargeCommand(tenantId, charges[1].Id, "Перше заняття — безкоштовно"), cancellationToken)
            .ConfigureAwait(false);

        var proposed = await CreateRenterAsync(services, faker, ProposedRenterEmail, 1, ["Pilates"], cancellationToken).ConfigureAwait(false);
        await propose.HandleAsync(new ProposeHostLeaseCommand(
                tenantId, proposed.ActorId, HallId: null, now.AddDays(7), now.AddDays(97), RatePerClassKopecks), cancellationToken)
            .ConfigureAwait(false);

        var ended = await CreateRenterAsync(services, faker, EndedRenterEmail, 2, ["Vinyasa"], cancellationToken).ConfigureAwait(false);
        var endedLease = await propose
            .HandleAsync(new ProposeHostLeaseCommand(
                tenantId, ended.ActorId, HallId: null, today, now.AddDays(30), RatePerClassKopecks), cancellationToken)
            .ConfigureAwait(false);
        await accept.HandleAsync(new AcceptHostLeaseCommand(tenantId, endedLease.Id, ended.ActorId), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<EndHostLeaseHandler>()
            .HandleAsync(new EndHostLeaseCommand(tenantId, endedLease.Id, "За взаємною згодою"), cancellationToken)
            .ConfigureAwait(false);

        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
    }

    // Where the next `count` classes go: every other day at 09:00 UTC, starting two days after whichever is
    // LATER — today, or the last class already on the calendar. Counting from the last one is the point: the
    // first version counted from today every time, so a top-up on the second day asked for a slot the first
    // seed had already put there, and the availability guard refused it.
    internal static IReadOnlyList<DateTimeOffset> NextClassStarts(DateTimeOffset today, DateTimeOffset? latestUpcomingStart, int count)
    {
        var lastDay = latestUpcomingStart is { } latest
            ? new DateTimeOffset(latest.UtcDateTime.Date, TimeSpan.Zero)
            : today;
        var firstDay = (lastDay > today ? lastDay : today).AddDays(2);
        return [.. Enumerable.Range(0, count).Select(i => firstDay.AddDays(i * 2).AddHours(9))];
    }

    private static async Task CreateUpcomingClassesAsync(
        IServiceProvider services, TenantId tenantId, PlatformActorId renter, IReadOnlyList<DateTimeOffset> starts,
        CancellationToken cancellationToken)
    {
        var createSlot = services.GetRequiredService<CreateScheduleSlotHandler>();
        for (var i = 0; i < starts.Count; i++)
        {
            await createSlot.HandleAsync(new CreateScheduleSlotCommand(
                    tenantId, "Хатха-йога", starts[i], starts[i].AddHours(1), 12, "Hatha",
                    CoverImageUrl: await DemoPeople.UploadCoverAsync(services, tenantId, SeedImages.ClassCovers[i % SeedImages.ClassCovers.Length], cancellationToken)
                        .ConfigureAwait(false),
                    CreatedByActorId: renter), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    // A renter with fewer than the usual number of classes in the next month gets the difference. Skipped
    // quietly when the renter's lease no longer covers the hall: a class created then is the studio's own,
    // and seeding classes that raise no rent would only blur what the scenario is showing.
    private static async Task TopUpUpcomingClassesAsync(
        IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var renter = await services.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByEmailAsync(ActiveRenterEmail).ConfigureAwait(false);
        if (renter is null)
            return;

        var actor = new PlatformActorId(renter.Id);
        var now = SeedClock.Now(services);
        var upcoming = await services.GetRequiredService<IScheduleSlotRepository>()
            .GetOwnedOrLedInWindowAsync(actor, [], now, now.AddDays(UpcomingWindowDays), cancellationToken)
            .ConfigureAwait(false);
        if (upcoming.Count >= ClassesPerRenter)
            return;

        var leases = await services.GetRequiredService<IHostLeaseRepository>()
            .ListForGranteeAsync(actor, cancellationToken).ConfigureAwait(false);
        if (!leases.Any(l => l.TenantId == tenantId && l.AuthorisesAt(now, Guid.Empty)))
            return;

        var today = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var latest = upcoming.Count == 0 ? (DateTimeOffset?)null : upcoming.Max(slot => slot.ScheduledRange.StartUtc);
        await CreateUpcomingClassesAsync(
                services, tenantId, actor, NextClassStarts(today, latest, ClassesPerRenter - upcoming.Count), cancellationToken)
            .ConfigureAwait(false);
    }

    private static Task<DemoPeople.Practitioner> CreateRenterAsync(
        IServiceProvider services, Faker faker, string email, int index, string[] disciplines, CancellationToken cancellationToken) =>
        DemoPeople.CreatePractitionerAsync(
            services, email, faker.Name.FullName(), disciplines, hostTenantId: null,
            SeedImages.RenterAvatars[index], SeedImages.GallerySlice(4 + index, 4), cancellationToken);
}
