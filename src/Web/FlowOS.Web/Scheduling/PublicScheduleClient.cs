// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Integrations.Application.Feeds;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Scheduling.Application.Hiding;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using FlowOS.Web.SEO;

namespace FlowOS.Web.Scheduling;

public sealed class PublicScheduleClient : IPublicScheduleClient
{
    // ADR-0014 (#2454/#3152): each operation resolves its handlers/repositories from a fresh DI child scope
    // instead of constructor-injecting them, so overlapping calls on the same Blazor circuit never share
    // (and race on) the one circuit-scoped DbContext — the #2453 hazard. Every method opens ONE scope and
    // resolves everything it needs from it, so the tenant lookup and the slot/booking reads it composes
    // share a single DbContext within the call.
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PublicScheduleClient> _logger;

    public PublicScheduleClient(IServiceScopeFactory scopeFactory, ILogger<PublicScheduleClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
        string tenantSlug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var bookings = sp.GetRequiredService<IBookingRepository>();

        var tenant = await sp.GetRequiredService<ITenantRepository>().FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return (null, []);

        var now = DateTimeOffset.UtcNow;
        var slots = await sp.GetRequiredService<GetAvailableSlotsHandler>().HandleAsync(
            new GetAvailableSlotsQuery(tenant.Id, now, now.AddDays(14)),
            id => bookings.CountConfirmedForSlotAsync(tenant.Id, new SlotId(id), cancellationToken),
            cancellationToken).ConfigureAwait(false);

        return (tenant.Name, slots);
    }

    // #2846 — windowed, all-status discovery read. The bookable affordance a card derives from an Open slot
    // is a HINT (blueprint A.1.5 — server is the authority): the /s/{slug}/book/{id} route re-checks the
    // aggregate's own IsBookableAt + capacity at book time. Cancelled slots come through as facts (inert).
    public async Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
        string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var bookings = sp.GetRequiredService<IBookingRepository>();

        var tenant = await sp.GetRequiredService<ITenantRepository>().FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return (null, [], TrialClassPolicyResult.Disabled);

        // #4903 — the trial-policy read (Payments module, its own DbContext) is independent of the
        // slots read (Scheduling/Booking) and runs concurrently rather than adding its latency in
        // series — safe because the two never touch the same DbContext instance (ADR-0014's hazard
        // is same-context concurrency, not cross-module).
        var slotsTask = sp.GetRequiredService<GetPublicClassCalendarHandler>().HandleAsync(
            new GetPublicClassCalendarQuery(tenant.Id, from, to),
            id => bookings.CountConfirmedForSlotAsync(tenant.Id, new SlotId(id), cancellationToken),
            cancellationToken);
        var trialTask = sp.GetRequiredService<GetTrialClassPolicyQueryHandler>().HandleAsync(
            new GetTrialClassPolicyQuery(tenant.Id), cancellationToken);

        await Task.WhenAll(slotsTask, trialTask).ConfigureAwait(false);

        var slots = await slotsTask.ConfigureAwait(false);
        try
        {
            slots = await WithTeacherAvatarsAsync(sp, tenant.Id, slots, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The face is a garnish: a failed roster/avatar read costs the photos (the initial shows instead),
            // never the schedule the visitor came for — the same posture the feed-token lookup below takes.
            _logger.LogWarning(ex, "Public schedule: teacher avatars unavailable for tenant {TenantSlug}", tenantSlug);
        }

        return (tenant.Name, slots, await trialTask.ConfigureAwait(false));
    }

    // #6749 — the teacher's face on the class card. The photo is FlowOSUser.AvatarRef (platform user store,
    // Web layer), so the Scheduling projection cannot carry it: one roster read plus ONE batched avatar read
    // for the whole window, however many slots there are (a per-row lookup is the N+1 #2681 already named).
    internal static async Task<IReadOnlyList<PublicClassSlot>> WithTeacherAvatarsAsync(
        IServiceProvider sp, TenantId tenantId, IReadOnlyList<PublicClassSlot> slots, CancellationToken cancellationToken)
    {
        var instructorIds = slots.Where(s => s.InstructorId is not null).Select(s => s.InstructorId!.Value).ToHashSet();
        if (instructorIds.Count == 0)
            return slots;

        var roster = await sp.GetRequiredService<IStudioInstructorRepository>()
            .GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var actorByInstructor = roster
            .Where(i => instructorIds.Contains(i.Id.Value) && i.LinkedActorId is not null)
            .ToDictionary(i => i.Id.Value, i => i.LinkedActorId!.Value);
        if (actorByInstructor.Count == 0)
            return slots;

        var avatars = await sp.GetRequiredService<IPersonAvatarClient>()
            .GetManyAsync(actorByInstructor.Values.Distinct().ToList(), cancellationToken).ConfigureAwait(false);

        // #9977, DEC-139 — a teacher hidden from the catalogue (or any teacher while the projection is not seeded) stays on the card, but is not named in the page's structured data.
        var hidden = await sp.GetRequiredService<IPractitionerHiddenActors>()
            .GetAsync(HidingLevels.Catalogue, cancellationToken).ConfigureAwait(false);

        return slots
            .Select(s =>
            {
                if (s.InstructorId is not { } id || !actorByInstructor.TryGetValue(id, out var actor))
                    return s;

                var withFace = avatars.TryGetValue(actor.Value, out var avatarRef) ? s with { TeacherAvatarRef = avatarRef } : s;
                return hidden.Hides(actor) ? withFace with { InstructorNameableInMarkup = false } : withFace;
            })
            .ToList();
    }

    // #8104 — `slot.Capacity ?? 0 - confirmed` parsed as `slot.Capacity ?? (0 - confirmed)` since the capacity became nullable (#7306): the booked seats
    // were ignored whenever a capacity existed, and the page showed every seat free. A draft's missing capacity has no seats.
    internal static int SeatsLeft(int? capacity, int confirmed) => Math.Max(0, (capacity ?? 0) - confirmed);

    public async Task<PublicSlotLookup> GetSlotDetailAsync(
        string tenantSlug, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var tenant = await sp.GetRequiredService<ITenantRepository>().FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return new PublicSlotLookup(null, AlreadyStarted: false);

        // #3745 — the launch gate: a direct visit to /s/{slug}/book/{slotId} must refuse server-side, not
        // merely lose the button that would have led here. Folded into the same "nothing to book" null
        // BookingPage already treats as NotFound — a gated tenant reads exactly like an unbookable slot.
        if (!tenant.IsBookingOpen(DateTimeOffset.UtcNow))
            return new PublicSlotLookup(null, AlreadyStarted: false);

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindAsync(new ScheduleSlotId(slotId), tenant.Id, cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return new PublicSlotLookup(null, AlreadyStarted: false);

        // #6767 — a by-invitation session is offered to nobody on a public surface: the list queries already drop
        // it (GetPublicOpenSlots / GetPublicClassCalendar), and a direct visit to /s/{slug}/book/{slotId} must
        // refuse the same way — folded into the one "nothing to book" answer like every other unbookable case,
        // so a guessed or forwarded link neither shows the session nor confirms it exists.
        if (slot.ByInvitation)
            return new PublicSlotLookup(null, AlreadyStarted: false);

        // #9975, DEC-139 — a class of someone hidden everywhere (an account lock) is not bookable at its direct address either, and a guessed or kept link neither shows it nor confirms it exists: the same «nothing to book»
        // answer as every other unbookable case. While the hiding projection is not seeded this answers the same for every class (fail closed).
        if ((await HiddenSlotFilter.WithoutHiddenAsync(
                [slot], sp.GetRequiredService<ISchedulingHiddenActors>(), sp.GetRequiredService<IStudioInstructorRepository>(), cancellationToken).ConfigureAwait(false)).Count == 0)
            return new PublicSlotLookup(null, AlreadyStarted: false);

        // #3794 — the one reason worth naming: a still-open slot whose start time has passed. Anything
        // else unbookable about it (cancelled, full is checked below, not yet released) stays folded into
        // the same NotFound message #3745 already settled on.
        if (slot.Status == ScheduleSlotStatus.BookingOpen && slot.ScheduledRange.StartUtc <= DateTimeOffset.UtcNow)
            return new PublicSlotLookup(null, AlreadyStarted: true);

        if (!slot.IsBookableAt(DateTimeOffset.UtcNow))
            return new PublicSlotLookup(null, AlreadyStarted: false);

        // #14109 / DEC-233 — this page books the hall of a hybrid class, so only the people in the hall take its seats. An individual class is one person, whichever way they come.
        var bookings = sp.GetRequiredService<IBookingRepository>();
        var confirmed = slot.Format == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Hybrid && slot.EventType != ScheduleEventType.Individual
            ? (await bookings.CountConfirmedInPersonForSlotsAsync([new SlotId(slotId)], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(new SlotId(slotId))
            : await bookings.CountConfirmedForSlotAsync(tenant.Id, new SlotId(slotId), cancellationToken).ConfigureAwait(false);
        var available = ClassConfidentiality.SeatsToShow(slot.IsConfidential, slot.Capacity ?? 0, SeatsLeft(slot.Capacity, confirmed));

        // #3884 — the slot's own cover image, or its hall's photo, or nothing (same chain the discovery
        // views resolve in GetAvailableSlotsHandler.ImageUrl — one slot here, so no batching to do).
        // #4952 — a tenant-owned off-site slot (no HallId) has no hall photo to fall back to.
        var imageUrl = slot.CoverImageUrl
            ?? (slot.HallId is { } hallId
                ? (await sp.GetRequiredService<IHallRepository>().FindAsync(hallId, tenant.Id, cancellationToken).ConfigureAwait(false))?.PhotoUrl
                : null);

        // #5450 — who teaches, and whether their name leads anywhere. Same two-step resolution
        // StudioPublicHomeClient performs for the front door's teachers region, for one instructor
        // rather than a roster: the roster entry for the display name, and the practitioner profile
        // behind its linked actor for the slug — the slug only when that profile is Active, so the
        // page renders a link exactly when there is a live page at the other end of it.
        string? instructorName = null;
        string? instructorProfileSlug = null;
        string? instructorAvatarUrl = null;
        var instructorNameable = true;
        if (slot.InstructorId is { } instructorId)
        {
            var instructor = await sp.GetRequiredService<IStudioInstructorRepository>()
                .FindAsync(instructorId, tenant.Id, cancellationToken).ConfigureAwait(false);
            instructorName = instructor?.DisplayName;
            instructorAvatarUrl = instructor?.AvatarUrl;

            if (instructor?.LinkedActorId is { } linkedActorId)
            {
                // #6746 — a LINKED teacher's face is the person's own and wins over a roster upload, the same
                // «one face» rule StudioPublicHomeClient applies (#5537).
                var personAvatar = await sp.GetRequiredService<FlowOS.Web.Profile.IPersonAvatarClient>()
                    .GetAsync(linkedActorId, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(personAvatar))
                    instructorAvatarUrl = $"/media/{personAvatar}";

                var profile = await sp.GetRequiredService<IPractitionerProfileRepository>()
                    .FindByActorAsync(linkedActorId, cancellationToken).ConfigureAwait(false);
                if (profile is { IsLinkable: true })
                    instructorProfileSlug = profile.Slug.Value;

                // #9977, DEC-139 — a teacher hidden from the catalogue (or any linked teacher while the projection is not seeded) stays on the card but is not named in the page's structured data.
                instructorNameable = !(await sp.GetRequiredService<IPractitionerHiddenActors>()
                    .GetAsync(HidingLevels.Catalogue, cancellationToken).ConfigureAwait(false)).Hides(linkedActorId);
            }
        }

        var detail = new PublicSlotDetail(slot.Id.Value, slot.Title, slot.ScheduledRange.StartUtc, slot.ScheduledRange.EndUtc, slot.Capacity ?? 0, available, tenant.Name, tenant.Id, slot.Owner, slot.PriceKopecks, slot.Discipline, imageUrl, slot.Description, instructorName, instructorProfileSlug,
            instructorAvatarUrl, string.IsNullOrEmpty(tenant.LogoRef) ? null : $"/media/{tenant.LogoRef}",
            slot.EventType.ToString(), slot.Format.ToString(), tenant.Accent?.Hex, tenant.Accent?.InkHex, instructorNameable);
        detail = detail with
        {
            BookingOpenedAtUtc = slot.BookingOpenedAtUtc,   // #10148 — Offer.validFrom
            Confidential = slot.IsConfidential,
            ActorRoute = sp.GetRequiredService<FlowOS.Web.Booking.ActorSlotBooker>().CanBook(slot),
        };
        return new PublicSlotLookup(detail, AlreadyStarted: false);
    }

    // #4087 — BookingOpen slots only (matches the "Sessions" region's own wording: upcoming BOOKABLE
    // sessions), 90-day discovery window (same horizon /discover uses), capped so a very active teacher's
    // profile doesn't render an unbounded list.
    public async Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
        Guid instructorActorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var now = DateTimeOffset.UtcNow;
        var slots = await sp.GetRequiredService<GetPublicOpenSlotsHandler>()
            .HandleAsync(new GetPublicOpenSlotsQuery(now, now.AddDays(90)), cancellationToken)
            .ConfigureAwait(false);

        // #6676/#6678 — whose class it is: the roster instructor, or the practitioner who OWNS it (DEC-094
        // rule 1/6 — the owner's is the public offer). A venue-less slot has no roster instructor, and a
        // hoteling slot whose owner has no roster entry at the studio has none either; both are found by
        // ownership. One slot is one row however many of the two match.
        var mine = slots
            .Where(s => s.InstructorActorId == instructorActorId || s.OwnerActorId == instructorActorId)
            // #11449 — the slot id breaks a tie: the profile's booking key books «the first» row, and two classes at one start must not swap places between reads.
            .OrderBy(s => s.StartUtc)
            .ThenBy(s => s.SlotId)
            .Take(20)
            .ToList();
        if (mine.Count == 0) return [];

        var tenants = sp.GetRequiredService<ITenantRepository>();
        var tenantInfo = new Dictionary<Guid, (string Name, string Slug, string? Street, string? Locality)>();
        foreach (var tenantId in mine.Where(s => s.TenantId.HasValue).Select(s => s.TenantId!.Value).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            if (tenant is not null) tenantInfo[tenantId] = (tenant.Name, tenant.Slug, tenant.StreetAddress, tenant.AddressLocality);
        }

        // #4903 — one trial-policy lookup per distinct tenant in the batch, not per session row
        // (spec → Trial offer mark, "batched, not per-row").
        var trialByTenant = new Dictionary<Guid, TrialClassPolicyResult>();
        var trialPolicies = sp.GetRequiredService<GetTrialClassPolicyQueryHandler>();
        foreach (var tenantId in tenantInfo.Keys)
        {
            trialByTenant[tenantId] = await trialPolicies.HandleAsync(
                new GetTrialClassPolicyQuery(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);
        }

        return mine
            .Where(s => s.TenantId is not { } tid || tenantInfo.ContainsKey(tid))
            .Select(s =>
            {
                if (s.TenantId is not { } tid)
                    return new PublicPractitionerSessionDto(s.SlotId, null, null, s.Title, s.StartUtc, s.EndUtc, null, s.PriceKopecks, s.Format);
                var (name, slug, street, locality) = tenantInfo[tid];
                return new PublicPractitionerSessionDto(s.SlotId, slug, name, s.Title, s.StartUtc, s.EndUtc, trialByTenant[tid], s.PriceKopecks, s.Format, street, locality);
            })
            .ToList();
    }

    public async Task<StudioNapProfile?> GetStudioNapProfileAsync(
        string tenantSlug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return null;

        var now = DateTimeOffset.UtcNow;
        return new StudioNapProfile(
            tenant.Name,
            tenant.StreetAddress,
            tenant.AddressLocality,
            tenant.Telephone,
            tenant.GoogleBusinessProfileUrl,
            tenant.IsBookingOpen(now),
            tenant.BookingOpensAtUtc,
            tenant.LogoRef,
            await StudioBusinessFactsReader.ReadAsync(scope.ServiceProvider, tenant, cancellationToken).ConfigureAwait(false));
    }

    // #5456 — read-only status lookup, same handler PublicCalendarFeedClient.GetStudioStatusAsync reads
    // for the Settings body; the URL format mirrors PublicCalendarFeedClient.ToStatus exactly (the
    // blueprint's own "URL structure" contract, not a value owned by either class).
    public async Task<CatalogSchedule> GetCatalogScheduleAsync(CatalogScheduleRequest request, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await new CatalogScheduleReader(scope.ServiceProvider).ReadAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> GetStudioFeedSubscribeUrlAsync(
        string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var tenant = await sp.GetRequiredService<ITenantRepository>().FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return null;

        // #5456/review — the subscribe link is a clean-omission affordance (IcalFeedEndpoints.HandleAsync
        // carries the same idiom): if the Integrations read is unavailable, the whole public schedule page
        // must still render, just without this link, not fail the render pipeline.
        TenantFeedTokenStatusDto status;
        try
        {
            status = await sp.GetRequiredService<GetTenantFeedTokenForActorHandler>()
                .HandleAsync(new GetTenantFeedTokenForActorQuery(tenant.Id, FeedKind.PublicCalendar), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Public schedule: feed token lookup unavailable for tenant {TenantSlug}", tenantSlug);
            return null;
        }

        return status is { IsActive: true, SubscribeToken: { } token }
            ? $"{webhookBaseUrl.TrimEnd('/')}/feeds/ical/{token}.ics"
            : null;
    }
}
