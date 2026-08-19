// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Tenants;

// #3521 — "studios near a point". Cross-tenant BY DESIGN, same voluntary per-method scoping pattern as
// SearchPractitionersQuery/GetPublicOpenSlotsQuery — there is no global EF tenant query filter in this
// codebase, so this query's own predicate (Active + has coordinates) IS its scoping rule, stated here
// rather than left implicit.
public sealed record GetNearbyTenantsQuery(GeoCoordinates Point, double RadiusKm, int Take = 20);

public sealed record NearbyTenantReadModel(
    TenantId TenantId,
    string Name,
    string Slug,
    string? AddressLocality,
    double DistanceKm);

public sealed class GetNearbyTenantsHandler
{
    private readonly ITenantRepository _repository;

    public GetNearbyTenantsHandler(ITenantRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<NearbyTenantReadModel>> HandleAsync(
        GetNearbyTenantsQuery query, CancellationToken cancellationToken)
    {
        // ITenantRepository.ListActiveWithCoordinatesAsync already excludes coordinate-less tenants — the
        // invariant "a coordinate-less tenant is never returned by near-me" is enforced there, once, by
        // construction, so this handler cannot forget it.
        var candidates = await _repository
            .ListActiveWithCoordinatesAsync(cancellationToken)
            .ConfigureAwait(false);

        return candidates
            .Select(t => (Tenant: t, DistanceKm: query.Point.DistanceKm(t.Coordinates!.Value)))
            .Where(x => x.DistanceKm <= query.RadiusKm)
            .OrderBy(x => x.DistanceKm)
            .Take(query.Take)
            .Select(x => new NearbyTenantReadModel(
                x.Tenant.Id, x.Tenant.Name, x.Tenant.Slug, x.Tenant.AddressLocality, x.DistanceKm))
            .ToList();
    }
}
