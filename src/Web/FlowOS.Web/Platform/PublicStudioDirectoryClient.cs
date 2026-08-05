using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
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
}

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

        var candidateIds = candidates.Select(t => t.Id).ToList();

        var publishedTenantIds = await sp.GetRequiredService<IContentPageRepository>()
            .ListTenantIdsWithPublishedPageAsync(candidateIds, cancellationToken)
            .ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;
        var bookableTenantIds = (await sp.GetRequiredService<IScheduleSlotRepository>()
                .GetBookingOpenByTenantIdsAndDateRangeAsync(candidateIds, now, now.Add(BookableHorizon), cancellationToken)
                .ConfigureAwait(false))
            .Select(s => s.TenantId)
            .ToHashSet();

        var listable = candidates
            .Where(t => publishedTenantIds.Contains(t.Id) || bookableTenantIds.Contains(t.Id))
            .Select(t => new StudioDirectoryListItemDto(t.Name, t.Slug, t.AddressLocality))
            .ToList();

        return (listable, hasMore);
    }
}
