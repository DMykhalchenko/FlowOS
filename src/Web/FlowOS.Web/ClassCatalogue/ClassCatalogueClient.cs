// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Platform;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Caching.Hybrid;

namespace FlowOS.Web.ClassCatalogue;

public interface IClassCatalogueClient
{
    /// <summary>The pages the catalogue would have right now, and what it could not place (#9976, visibility baseline §4.2 and §4.3).</summary>
    Task<ClassCatalogueSupply> GetSupplyAsync(CancellationToken cancellationToken);

    /// <summary>The rows of one page — the classes the counts of <see cref="GetSupplyAsync"/> were made from, so a page cannot list a class its own number leaves out. The root page has none.</summary>
    Task<ClassCataloguePageContent> GetPageAsync(ClassCatalogueTarget target, CancellationToken cancellationToken);

    /// <summary>Every class the catalogue placed, with its city, group, space and teacher — what the links into the catalogue (a space's, a teacher's) are chosen from.</summary>
    Task<IReadOnlyList<ClassCataloguePlaced>> GetPlacedAsync(CancellationToken cancellationToken);

    /// <summary>The rows of one page over the calendar's longer window (D52-C16b). Only the calendar and a chosen date ask for it: a page's existence and figures come from the fortnight.</summary>
    Task<ClassCataloguePageContent> GetCalendarAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) => GetPageAsync(target, cancellationToken);

    /// <summary>The preview a name opens (D52-C16c); null when there is nothing to show, and then the name is only its link.</summary>
    Task<ClassCataloguePeek?> GetPeekAsync(ClassCataloguePeekSubject subject, CancellationToken cancellationToken) => Task.FromResult<ClassCataloguePeek?>(null);
}

/// <summary>
/// The Web-layer client of the class catalogue (ADR-0014): one fresh scope per operation, composing two module reads that do not
/// know each other — the listable places (Platform, through the single listability rule) and the open public slots of the next
/// sixty days, of which every figure and page uses the first fourteen (Scheduling, with a teacher hidden from the catalogue already dropped, DEC-139 item 4 and §8: an unready
/// projection returns nothing, so the catalogue shows nothing rather than a hidden person).
/// </summary>
internal sealed class ClassCatalogueClient(
    IServiceScopeFactory scopeFactory, TimeProvider clock, HybridCache cache, ILogger<ClassCatalogueClient> logger) : IClassCatalogueClient
{
    // The catalogue is read by every visitor and every crawler and by the sitemap; the platform-wide read (every listable place, every open slot of
    // a fortnight) is one for all of them. A minute is shorter than anything a class's start time or a booking changes the page by.
    private const string CacheKey = "class-catalogue-placement";
    private static readonly HybridCacheEntryOptions CacheFor = PublicReadCache.For(TimeSpan.FromSeconds(60));

    public async Task<ClassCatalogueSupply> GetSupplyAsync(CancellationToken cancellationToken) =>
        (await ReadAsync(cancellationToken).ConfigureAwait(false)).Supply;

    public async Task<IReadOnlyList<ClassCataloguePlaced>> GetPlacedAsync(CancellationToken cancellationToken) =>
        (await ReadAsync(cancellationToken).ConfigureAwait(false)).Classes;

    public async Task<ClassCataloguePageContent> GetPageAsync(ClassCatalogueTarget target, CancellationToken cancellationToken)
    {
        var placement = await ReadAsync(cancellationToken).ConfigureAwait(false);
        return ClassCataloguePageContent.For(target, placement.Classes);
    }

    public async Task<ClassCataloguePageContent> GetCalendarAsync(ClassCatalogueTarget target, CancellationToken cancellationToken)
    {
        var placement = await ReadAsync(cancellationToken).ConfigureAwait(false);
        return ClassCataloguePageContent.For(target, placement.Calendar);
    }

    public async Task<ClassCataloguePeek?> GetPeekAsync(ClassCataloguePeekSubject subject, CancellationToken cancellationToken)
    {
        var placement = await ReadAsync(cancellationToken).ConfigureAwait(false);
        var teacher = subject.Kind == ClassCataloguePeekKind.Teacher;
        var theirs = placement.Calendar
            .Where(c => string.Equals(teacher ? c.TeacherSlug : c.Place?.Slug, subject.Slug, StringComparison.Ordinal))
            .OrderBy(c => c.Slot.StartUtc).ThenBy(c => c.Slot.SlotId)
            .ToList();
        if (theirs.Count == 0)
            return null;

        List<ClassCatalogueRow> rows = [.. theirs.Select(ClassCataloguePageContent.RowOf)];
        if (!teacher)
        {
            var place = theirs[0].Place!;
            var inPerson = theirs.FirstOrDefault(c => c.City != ICityReference.OnlineSlug);
            return new ClassCataloguePeek(
                null,
                new ClassCataloguePeekSpace(
                    place.Name, place.StreetAddress, place.AddressLocality, inPerson?.City, inPerson?.District,
                    theirs.Any(c => c.HasShelter), theirs.Any(c => c.HasGenerator), place.LogoRef),
                rows);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var profile = await scope.ServiceProvider.GetRequiredService<GetPublicProfileBySlugHandler>()
            .HandleAsync(new GetPublicProfileBySlugQuery(subject.Slug), cancellationToken).ConfigureAwait(false);
        if (profile is null)
            return null;

        var photo = await scope.ServiceProvider.GetRequiredService<IPersonAvatarClient>()
            .GetAsync(new PlatformActorId(profile.ActorId), cancellationToken).ConfigureAwait(false);
        var taxonomy = scope.ServiceProvider.GetRequiredService<IDisciplineTaxonomyReader>().GetAll();
        return new ClassCataloguePeek(
            new ClassCataloguePeekTeacher(
                profile.DisplayName,
                profile.City,
                profile.YearsOfPractice(clock.GetUtcNow().Year),
                [.. profile.Disciplines.Select(d => DisciplineDisplayName.Resolve(d.Name, taxonomy))],
                theirs.Any(c => c.City == ICityReference.OnlineSlug),
                [.. theirs.Where(c => c.District is not null).Select(c => new ClassCataloguePeekDistrict(c.City, c.District!)).Distinct()], photo),
            null,
            rows);
    }

    private ValueTask<ClassCataloguePlacement> ReadAsync(CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(
            CacheKey, this, static async (self, ct) => await self.ReadUncachedAsync(ct).ConfigureAwait(false),
            CacheFor, cancellationToken: cancellationToken);

    private async Task<ClassCataloguePlacement> ReadUncachedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var from = clock.GetUtcNow();
        var to = from.AddDays(ClassCatalogueThresholds.CalendarDays);
        var fortnight = from.AddDays(ClassCatalogueThresholds.WindowDays);

        var places = await sp.GetRequiredService<IPublicStudioDirectoryClient>().GetAllListablePlacesAsync(cancellationToken).ConfigureAwait(false);
        var slots = await sp.GetRequiredService<GetPublicOpenSlotsHandler>()
            .HandleAsync(new GetPublicOpenSlotsQuery(from, to, HideLevel: HidingLevels.Catalogue), cancellationToken)
            .ConfigureAwait(false);

        var byTenant = places.ToDictionary(p => p.TenantId.Value);
        ClassCataloguePlacement PlaceUntil(DateTimeOffset until, IReadOnlyList<PublicSlotDto> window) => ClassCatalogueSupplyBuilder.Place(
            from, until, window, byTenant,
            sp.GetRequiredService<ICityReference>(),
            sp.GetRequiredService<ICatalogueReader>(),
            sp.GetRequiredService<IDisciplineTaxonomyReader>());

        var placement = PlaceUntil(to, slots);

        placement = await WithSeatsAndTrialAsync(sp, placement, cancellationToken).ConfigureAwait(false);
        placement = await WithQueueAsync(sp, placement, cancellationToken).ConfigureAwait(false);
        placement = await ClassCataloguePlaceFacts.AddAsync(sp, placement, cancellationToken).ConfigureAwait(false);
        // The pages, their counts and everything linked to them are the fortnight's: a class in seven weeks makes no page.
        var supply = PlaceUntil(fortnight, [.. slots.Where(s => s.StartUtc < fortnight)]).Supply;
        placement = placement.Windowed(supply, fortnight);

        // A locality with no entry has no page and is logged, never transliterated on the fly (§4.1). One line per read, names only.
        if (supply.UnknownLocalities.Count > 0)
            logger.LogInformation("Class catalogue: {Count} listable localities are not in the city list: {Localities}", supply.UnknownLocalities.Count, string.Join(" | ", supply.UnknownLocalities));

        return placement;
    }

    // The two facts a row adds to the slot (#9976 4b): the seats still free — capacity minus the confirmed bookings, counted for every placed class in one read, which is the only
    // thing a page derives from students and is already public on the studio page — the teacher's public profile, and what the first class costs at the hosting space, from that space's own trial policy.
    private static async Task<ClassCataloguePlacement> WithSeatsAndTrialAsync(IServiceProvider sp, ClassCataloguePlacement placement, CancellationToken cancellationToken)
    {
        if (placement.Classes.Count == 0)
            return placement;

        var confirmed = await sp.GetRequiredService<IBookingRepository>()
            .CountConfirmedForSlotsAsync([.. placement.Classes.Select(c => new SlotId(c.Slot.SlotId))], cancellationToken).ConfigureAwait(false);

        var trials = new Dictionary<Guid, TrialClassPolicyResult>();
        var policy = sp.GetRequiredService<GetTrialClassPolicyQueryHandler>();
        foreach (var tenant in placement.Classes.Select(c => c.Slot.TenantId).Where(t => t is not null).Select(t => t!.Value).Distinct())
            trials[tenant] = await policy.HandleAsync(new GetTrialClassPolicyQuery(new TenantId(tenant)), cancellationToken).ConfigureAwait(false);

        var slugs = (await sp.GetRequiredService<IPractitionerProfileRepository>().ListPublicProfilesAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(r => r.ActorId.Value, r => r.Slug);

        return placement with
        {
            Classes =
            [
                .. placement.Classes.Select(c => c with
                {
                    TeacherSlug = (c.Slot.InstructorActorId ?? c.Slot.OwnerActorId) is { } teacher && slugs.TryGetValue(teacher, out var slug) ? slug : null,
                    FreeSeats = c.Slot.Capacity > 0
                        ? ClassConfidentiality.SeatsToShow(c.Slot.Confidential, c.Slot.Capacity, Math.Max(0, c.Slot.Capacity - confirmed.GetValueOrDefault(new SlotId(c.Slot.SlotId))))
                        : null,
                    TrialKopecks = TrialLabelKopecks(c.Slot, c.Slot.TenantId is { } t && trials.TryGetValue(t, out var trial) ? trial : null),
                }),
            ],
        };
    }

    // D52-C16b — the length of the queue of each full class. A count only: no entry, and nobody in it, leaves this method.
    internal static async Task<ClassCataloguePlacement> WithQueueAsync(IServiceProvider sp, ClassCataloguePlacement placement, CancellationToken cancellationToken)
    {
        var full = placement.Classes.Where(c => c.FreeSeats is 0 && !c.Slot.Confidential).Select(c => new SlotId(c.Slot.SlotId)).ToList();
        if (full.Count == 0)
            return placement;

        var queued = (await sp.GetRequiredService<IWaitlistRepository>().GetBySlotIdsAsync(full, cancellationToken).ConfigureAwait(false))
            .Where(e => e.Status == WaitlistStatus.Queued)
            .GroupBy(e => e.SlotId.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        return placement with { Classes = [.. placement.Classes.Select(c => c with { QueueLength = queued.GetValueOrDefault(c.Slot.SlotId) })] };
    }

    // #11986 — the trial price a catalogue row shows: only where it applies, an ordinary class, one-off or recurring
    // (TrialEligibilityLookup.IsRegularClass); null when the studio's policy is off or the event is a masterclass or an individual session.
    // #12055 — and exactly as the booking gets it: never on a free or unpriced class or one without a discipline (the lookup offers
    // no trial there), and never above the class price (the order is written at the lower of the two).
    // #12660 — the class's own first-class offer (Free, Percent n) decides first, at the price the booking charges (TrialOffer.PriceFor); only a class that offers
    // nothing falls back to the studio's policy, exactly as TrialEligibilityLookup orders them.
    internal static long? TrialLabelKopecks(PublicSlotDto slot, TrialClassPolicyResult? trial) =>
        FlowOS.Web.Booking.FirstClassMark.Kopecks(slot.EventType, slot.PriceKopecks, slot.Discipline, slot.TrialOfferKind, slot.TrialOfferPercent, trial);
}
