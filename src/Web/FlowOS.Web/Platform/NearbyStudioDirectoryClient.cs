// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

public sealed record NearbyStudioListItemDto(
    string Name,
    string Slug,
    string? AddressLocality,
    double DistanceKm);

public interface INearbyStudioDirectoryClient
{
    // #3521 — near-me discovery. Returns only studios that are BOTH within radius of `point` AND listable
    // (IPublicStudioDirectoryClient's own rule: a published Content Hub page or a bookable class — #3610/
    // #3726). Near-me is not a second, looser visibility rule; it is the near-me query intersected with
    // the same listability predicate every other public surface uses.
    Task<IReadOnlyList<NearbyStudioListItemDto>> GetNearbyListableStudiosAsync(
        GeoCoordinates point, double radiusKm, int take, CancellationToken cancellationToken);
}

public sealed class NearbyStudioDirectoryClient : INearbyStudioDirectoryClient
{
    // ADR-0014 (#2454/#3152): resolve everything from a fresh DI child scope per call — a public,
    // anonymous-reachable surface must never race the circuit's shared DbContext.
    private readonly IServiceScopeFactory _scopeFactory;

    public NearbyStudioDirectoryClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<NearbyStudioListItemDto>> GetNearbyListableStudiosAsync(
        GeoCoordinates point, double radiusKm, int take, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var nearby = await sp.GetRequiredService<GetNearbyTenantsHandler>()
            .HandleAsync(new GetNearbyTenantsQuery(point, radiusKm, take), cancellationToken)
            .ConfigureAwait(false);

        if (nearby.Count == 0)
            return [];

        // Unpaged listable-id set, same as DiscoverClient's location join (#3888) — near-me's own result
        // is already bounded by `take`, so intersecting against the full listable set costs one extra
        // read, not a second unbounded one.
        var listable = await sp.GetRequiredService<IPublicStudioDirectoryClient>()
            .GetAllListableStudiosAsync(cancellationToken)
            .ConfigureAwait(false);
        var listableIds = listable.Select(s => s.TenantId).ToHashSet();

        return nearby
            .Where(t => listableIds.Contains(t.TenantId))
            .Select(t => new NearbyStudioListItemDto(t.Name, t.Slug, t.AddressLocality, t.DistanceKm))
            .ToList();
    }
}
