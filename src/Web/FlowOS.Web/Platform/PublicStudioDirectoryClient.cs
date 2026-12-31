// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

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
        string? addressLocality, CancellationToken cancellationToken)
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
            .Select(t => new ListablePlaceRef(t.Id, t.Slug, t.Name, t.StreetAddress, t.AddressLocality, t.AddressDistrict, t.LogoRef))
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
