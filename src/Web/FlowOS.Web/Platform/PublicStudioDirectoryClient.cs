// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

public sealed record StudioDirectoryListItemDto(
    string Name,
    string Slug,
    string? AddressLocality,
    // #5490 — LogoRef is an opaque media key, never a URL (Tenant.LogoRef), same convention as
    // StudioPublicHomeClient/PublicScheduleClient's own projection of it. Resolved straight off the
    // Tenant row already read here, so batching costs nothing beyond adding the column to the select.
    string? LogoRef = null,
    // #7574 — the join key of the catalog's batch schedule read (CatalogScheduleRequest.TenantIds); the catalog card is the head of /s and
    // its nearest classes belong to this tenant. Trailing and defaulted: the positional test fakes stay valid.
    Guid TenantId = default,
    // #13032 — the card's cover, the photo the space's own page opens on (its gallery first, then a hall's), as a "/media/{ref}" src;
    // null draws the aura. The focus is the point of the space's OWN first photo, so a hall's photo keeps the centre.
    string? CoverSrc = null,
    double CoverFocusX = 0.5,
    double CoverFocusY = 0.5);

public interface IPublicStudioDirectoryClient
{
    // #3610 — the public studio directory. Owner ruling 2026-08-05: listing is DE-FACTO OPT-IN, not a
    // stored consent flag — a tenant that already has a public surface (a published Content Hub page,
    // or a bookable class) is listable. There is deliberately no separate "listed" field on Tenant.
    //
    // `take` is the CANDIDATE window (how many Active tenants to consider), not a target listable-row
    // count — the listability filter can shrink it, same "grow the window" paging as the practitioner
    // section (spec.md → Paging). HasMore reports whether unexplored candidates remain beyond `take`,
    // which is the only honest continuation signal here: there is no total-listable-count read, and a
    // sparse or empty window does not by itself mean nothing further exists.
    //
    // #7666 / D48-A7 — `amenityKeys` narrows the listable candidates to the places that declared EVERY one of
    // these system amenities. Unlike the listability rule it is applied BEFORE the window is cut (the read is
    // unpaged when keys are given): a match past the first `take` candidates must not read as «none». HasMore is
    // then exact — more matching places remain beyond `take`.
    //
    // #7687 / D51-L4 — `disciplineNames` (the disciplines of one direction) narrows them the same way, to the places
    // that welcome ANY of them (PlaceCharacteristics.DisciplinesWelcomed), and for the same reason is applied before
    // the window is cut.
    Task<(IReadOnlyList<StudioDirectoryListItemDto> Items, bool HasMore)> GetListableStudiosAsync(
        int take, CancellationToken cancellationToken, string? addressLocality = null,
        IReadOnlyList<string>? amenityKeys = null, IReadOnlyList<string>? disciplineNames = null);

    // #3888 — the set of localities a visitor may ever filter by: derived from LISTABLE tenants only
    // (the same predicate GetListableStudiosAsync applies), never from the raw Active set. Offering a
    // locality that maps to zero listable studios/practitioners would be a dead-end choice — this is
    // the guarantee that rules it out by construction rather than by a defensive empty-state message.
    // `AddressLocality` is owner-typed free text (Studio Settings), so values are grouped trimmed +
    // ordinal-ignore-case and the first-seen casing is what gets displayed.
    Task<IReadOnlyList<string>> GetListableLocalitiesAsync(CancellationToken cancellationToken);

    // #8389 — the total the catalogue switcher's «Простори» cell shows: every listable studio in the locality (all of
    // them when null), by the same predicate GetListableStudiosAsync applies, so the number and the list cannot differ.
    Task<int> CountListableStudiosAsync(string? addressLocality, CancellationToken cancellationToken);

    // #3888 — tenant ids for the practitioner-side location join (DiscoverClient): a practitioner has
    // no location of its own, only a Tenant it collaborates with, so the catalog's location filter
    // resolves to "which listable tenants sit in this locality" before it can resolve to "which
    // practitioners". Same listability rule as GetListableStudiosAsync/GetListableLocalitiesAsync — a
    // second, looser rule here would let a practitioner surface for a locality the Studios section
    // itself would never offer.
    Task<IReadOnlyList<TenantId>> GetListableTenantIdsAsync(string addressLocality, CancellationToken cancellationToken);

    // #3726 — every listable studio, unwindowed, for /sitemap.xml. It exists so that the sitemap and the
    // catalog cannot disagree about which studios are public: before this, the catalog applied the
    // listability rule above while the sitemap enumerated every Active tenant, so a studio the catalog
    // deliberately withheld was still handed to search engines. An opt-in that one public surface of two
    // honours is not an opt-in, so the predicate lives in ONE place and both callers reach it here.
    Task<IReadOnlyList<ListableStudioRef>> GetAllListableStudiosAsync(CancellationToken cancellationToken);

    // #9976 — the class catalogue's join of tenant -> city: the same listable set GetAllListableStudiosAsync reads (the one
    // listability rule, SelectListableAsync — the catalogue calls it, never restates it), with the two address fields the city
    // is resolved from. Unpaged, for the same reason the sitemap's read is.
    Task<IReadOnlyList<ListablePlaceRef>> GetAllListablePlacesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// A listable studio, reduced to what a public URL needs (#3726): the slug builds the address, and the
/// tenant id is the join key for anything the studio owns — a published content page carries its owner's
/// <c>TenantId</c>, so <c>/pages/{tenantSlug}/{pageSlug}</c> cannot be built without both halves.
/// </summary>
/// <remarks>
/// Carrying the id here is what keeps the listability rule in ONE place. The first version of this fix
/// returned slugs only, so the caller had to re-query the tenant table to map ids to slugs and then
/// intersect the two results on a string — which restated "a tenant is Active" a third time and made the
/// shared predicate true only for the studio URLs, not for the pages hanging off them.
/// </remarks>
public sealed record ListableStudioRef(TenantId TenantId, string Slug);

public sealed record ListablePlaceRef(TenantId TenantId, string Slug, string Name, string? StreetAddress, string? AddressLocality, string? AddressDistrict = null);

public sealed class PublicStudioDirectoryClient : IPublicStudioDirectoryClient
{
    // #3610 — how far ahead a class must be scheduled to count as "has bookable classes" for listing
    // purposes. Not a discovery calendar window (PublicScheduleClient's is 14 days for "what can I book
    // this week") — this is a one-time listability signal, so it looks further out: a studio that has
    // only published its class schedule for next month must not read as unlisted today.
    private static readonly TimeSpan BookableHorizon = TimeSpan.FromDays(90);

    // ADR-0014 (#2454/#3152): resolve everything from a fresh DI child scope per call, matching
    // PublicScheduleClient — a public page must never race the circuit's shared DbContext.
    private readonly IServiceScopeFactory _scopeFactory;

    public PublicStudioDirectoryClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<(IReadOnlyList<StudioDirectoryListItemDto> Items, bool HasMore)> GetListableStudiosAsync(
        int take, CancellationToken cancellationToken, string? addressLocality = null,
        IReadOnlyList<string>? amenityKeys = null, IReadOnlyList<string>? disciplineNames = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // #7666 / D48-A7 — an amenity filter cannot be applied AFTER windowing: the window is the first `take`
        // candidates by name, so the places that match could all sit past it and the feed would answer
        // «none» (and offer «Очистити») while a match exists. With amenity keys the read is unpaged, the
        // filters run, and only then is the visitor's window cut — the same unpaged read the locality
        // options and the sitemap already make.
        var filteredByAmenity = amenityKeys is { Count: > 0 } || disciplineNames is { Count: > 0 };

        // #11423 — a locality that names a city of the catalogue is one place however it is spelled («Київ», «Киев»), so
        // it cannot be narrowed by the repository's exact-text match: the read is unpaged and the city decides.
        var city = ResolveCity(sp, addressLocality);
        var unpaged = filteredByAmenity || city is not null;

        var (candidates, candidateTotal) = await sp.GetRequiredService<ITenantRepository>()
            .ListActiveAsync(0, unpaged ? int.MaxValue : take, cancellationToken, city is null ? addressLocality : null)
            .ConfigureAwait(false);

        var hasMore = !unpaged && candidateTotal > take;

        if (candidates.Count == 0)
            return ([], hasMore);

        if (city is not null)
            candidates = candidates.Where(t => InCity(sp, t.AddressLocality, city)).ToList();

        var listable = await SelectListableAsync(sp, candidates, cancellationToken).ConfigureAwait(false);

        if (filteredByAmenity)
        {
            var places = sp.GetRequiredService<FlowOS.Modules.Platform.Application.Places.IPlaceCharacteristicsRepository>();
            if (amenityKeys is { Count: > 0 })
            {
                var withAll = (await places.SearchTenantsByAmenitiesAsync(amenityKeys, cancellationToken).ConfigureAwait(false)).ToHashSet();
                listable = listable.Where(t => withAll.Contains(t.Id)).ToList();
            }

            if (disciplineNames is { Count: > 0 })
            {
                var welcoming = (await places.SearchByDisciplinesAsync(disciplineNames, cancellationToken).ConfigureAwait(false))
                    .Select(p => p.TenantId).ToHashSet();
                listable = listable.Where(t => welcoming.Contains(t.Id)).ToList();
            }

        }

        if (unpaged)
        {
            hasMore = listable.Count > take;
            listable = listable.Take(take).ToList();
        }

        var items = new List<StudioDirectoryListItemDto>(listable.Count);
        foreach (var tenant in listable)
            items.Add(await CardAsync(sp, tenant, cancellationToken).ConfigureAwait(false));

        return (items, hasMore);
    }

    // #13032 — halls are read only for a space with no gallery of its own, one read per such card of the window.
    private static async Task<StudioDirectoryListItemDto> CardAsync(IServiceProvider sp, Tenant tenant, CancellationToken cancellationToken)
    {
        var card = new StudioDirectoryListItemDto(tenant.Name, tenant.Slug, tenant.AddressLocality, tenant.LogoRef, tenant.Id.Value);

        if (tenant.Gallery.Count > 0)
            return card with { CoverSrc = $"/media/{tenant.Gallery.First().Key}", CoverFocusX = tenant.CoverFocusX, CoverFocusY = tenant.CoverFocusY };

        var halls = await sp.GetRequiredService<GetHallsHandler>()
            .HandleAsync(new GetHallsQuery(tenant.Id), cancellationToken).ConfigureAwait(false);

        return card with { CoverSrc = halls.Select(h => h.PhotoUrl).FirstOrDefault(url => url is not null) };
    }

    public async Task<int> CountListableStudiosAsync(string? addressLocality, CancellationToken cancellationToken)
        => (await GetAllListableTenantsAsync(addressLocality, cancellationToken).ConfigureAwait(false)).Count;

    // #3888 — unpaged, same shape as GetAllListableStudiosAsync: the option list a filter offers must
    // never itself be truncated by a candidate window, or a real locality could silently fail to appear.
    public async Task<IReadOnlyList<string>> GetListableLocalitiesAsync(CancellationToken cancellationToken)
    {
        var listable = await GetAllListableTenantsAsync(null, cancellationToken).ConfigureAwait(false);

        // #11423 — one city, one option: a spelling the catalogue knows («Киев», «Kyiv») is offered under the city's Ukrainian name.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tenant in listable)
        {
            if (string.IsNullOrWhiteSpace(tenant.AddressLocality))
                continue;

            var trimmed = tenant.AddressLocality.Trim();
            var name = ResolveCity(scope.ServiceProvider, trimmed)?.NameUk ?? trimmed;
            seen.TryAdd(name, name);
        }

        // #11449 (L1) — the alphabet of the reader (Ukrainian: …Е Є Ж…, І Ї Й), not the order of the code points.
        return seen.Values.OrderBy(v => v, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // #3888 — the practitioner-side join target: which listable tenants sit in this locality. Reuses the
    // exact candidate+listability path GetListableLocalitiesAsync/GetListableStudiosAsync use, so a
    // locality this returns nothing for can never be a value GetListableLocalitiesAsync offered.
    public async Task<IReadOnlyList<TenantId>> GetListableTenantIdsAsync(
        string addressLocality, CancellationToken cancellationToken)
    {
        var listable = await GetAllListableTenantsAsync(addressLocality, cancellationToken).ConfigureAwait(false);
        return listable.Select(t => t.Id).ToList();
    }

    private async Task<IReadOnlyList<Tenant>> GetAllListableTenantsAsync(
        string? addressLocality, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // Unpaged, matching GetAllListableStudiosAsync: an option list or a filter's join target must
        // see every candidate, not a windowed slice — the #3610 under-fill caveat applies to a paged
        // read, not to this one.
        var city = ResolveCity(sp, addressLocality);
        var (candidates, _) = await sp.GetRequiredService<ITenantRepository>()
            .ListActiveAsync(0, int.MaxValue, cancellationToken, city is null ? addressLocality : null)
            .ConfigureAwait(false);

        if (city is not null)
            candidates = candidates.Where(t => InCity(sp, t.AddressLocality, city)).ToList();

        return candidates.Count == 0
            ? []
            : await SelectListableAsync(sp, candidates, cancellationToken).ConfigureAwait(false);
    }

    private static City? ResolveCity(IServiceProvider sp, string? locality) =>
        sp.GetService<ICityReference>() is { } cities && cities.TryResolveLocality(locality, out var city) ? city : null;

    private static bool InCity(IServiceProvider sp, string? locality, City city) =>
        ResolveCity(sp, locality)?.Slug == city.Slug;

    public async Task<IReadOnlyList<ListableStudioRef>> GetAllListableStudiosAsync(
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // Unpaged, in one read. A sitemap wants the whole set by definition, and asking for more rows
        // than exist costs nothing — whereas a page size below the total would silently truncate the
        // index, which is the very defect #3726 exists to fix, reintroduced one layer down.
        var (candidates, _) = await sp.GetRequiredService<ITenantRepository>()
            .ListActiveAsync(0, int.MaxValue, cancellationToken)
            .ConfigureAwait(false);

        if (candidates.Count == 0)
            return [];

        var listable = await SelectListableAsync(sp, candidates, cancellationToken).ConfigureAwait(false);

        return listable
            .Where(t => !string.IsNullOrWhiteSpace(t.Slug))
            .Select(t => new ListableStudioRef(t.Id, t.Slug))
            .ToList();
    }

    public async Task<IReadOnlyList<ListablePlaceRef>> GetAllListablePlacesAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var (candidates, _) = await sp.GetRequiredService<ITenantRepository>()
            .ListActiveAsync(0, int.MaxValue, cancellationToken)
            .ConfigureAwait(false);

        if (candidates.Count == 0)
            return [];

        var listable = await SelectListableAsync(sp, candidates, cancellationToken).ConfigureAwait(false);

        return listable
            .Where(t => !string.IsNullOrWhiteSpace(t.Slug))
            .Select(t => new ListablePlaceRef(t.Id, t.Slug, t.Name, t.StreetAddress, t.AddressLocality, t.AddressDistrict))
            .ToList();
    }

    /// <summary>
    /// The listability rule itself — the single place it is expressed (#3726). Both public surfaces that
    /// answer "which studios are public" route through here, so neither can drift from the other.
    /// </summary>
    private static async Task<IReadOnlyList<Tenant>> SelectListableAsync(
        IServiceProvider sp, IReadOnlyList<Tenant> candidates, CancellationToken cancellationToken)
    {
        var pages = sp.GetRequiredService<IContentPageRepository>();
        var slots = sp.GetRequiredService<IScheduleSlotRepository>();
        var candidateIds = candidates.Select(t => t.Id).ToList();

        var publishedTenantIds = await pages
            .ListTenantIdsWithPublishedPageAsync(candidateIds, cancellationToken)
            .ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;
        var bookableTenantIds = await slots
                .ListTenantIdsWithBookingOpenSlotAsync(candidateIds, now, now.Add(BookableHorizon), cancellationToken)
                .ConfigureAwait(false);

        // DEC-401 / #10222 — the one place a studio is kept out of every list: discover, the localities, the class
        // catalogue, the sitemap and the places all read through here, so a review account's studio is withheld by
        // asking once. Asked of the platform, not restated: the fact is derived from the owning account.
        var withheld = await sp.GetRequiredService<IWithheldTenants>()
            .WithheldAmongAsync(candidateIds, cancellationToken)
            .ConfigureAwait(false);

        return candidates
            .Where(t => !withheld.Contains(t.Id))
            .Where(t => publishedTenantIds.Contains(t.Id) || bookableTenantIds.Contains(t.Id))
            .ToList();
    }
}
