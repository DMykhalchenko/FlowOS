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
    Task<IReadOnlyList<TenantId>> GetListableTenantIdsAsync(string? addressLocality, CancellationToken cancellationToken);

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

public sealed record ListablePlaceRef(TenantId TenantId, string Slug, string Name, string? StreetAddress, string? AddressLocality, string? AddressDistrict = null, string? LogoRef = null);
