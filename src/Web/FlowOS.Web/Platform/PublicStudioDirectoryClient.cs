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
    string? AddressLocality);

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
    Task<(IReadOnlyList<StudioDirectoryListItemDto> Items, bool HasMore)> GetListableStudiosAsync(
        int take, CancellationToken cancellationToken);

    // #3726 — every listable studio, unwindowed, for /sitemap.xml. It exists so that the sitemap and the
    // catalog cannot disagree about which studios are public: before this, the catalog applied the
    // listability rule above while the sitemap enumerated every Active tenant, so a studio the catalog
    // deliberately withheld was still handed to search engines. An opt-in that one public surface of two
    // honours is not an opt-in, so the predicate lives in ONE place and both callers reach it here.
    Task<IReadOnlyList<ListableStudioRef>> GetAllListableStudiosAsync(CancellationToken cancellationToken);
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
        int take, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var (candidates, candidateTotal) = await sp.GetRequiredService<ITenantRepository>()
            .ListActiveAsync(0, take, cancellationToken)
            .ConfigureAwait(false);

        var hasMore = candidateTotal > take;

        if (candidates.Count == 0)
            return ([], hasMore);

        var listable = await SelectListableAsync(sp, candidates, cancellationToken).ConfigureAwait(false);
        return (listable.Select(t => new StudioDirectoryListItemDto(t.Name, t.Slug, t.AddressLocality)).ToList(), hasMore);
    }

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
        var bookableTenantIds = (await slots
                .GetBookingOpenByTenantIdsAndDateRangeAsync(candidateIds, now, now.Add(BookableHorizon), cancellationToken)
                .ConfigureAwait(false))
            .Select(s => s.TenantId)
            .ToHashSet();

        return candidates
            .Where(t => publishedTenantIds.Contains(t.Id) || bookableTenantIds.Contains(t.Id))
            .ToList();
    }
}
