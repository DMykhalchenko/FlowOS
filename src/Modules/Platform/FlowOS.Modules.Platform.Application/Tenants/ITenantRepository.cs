// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.Tenants;

public interface ITenantRepository
{
    Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken);
    Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken);

    // #3610 — the public studio directory pages through Active tenants as CANDIDATES before the
    // listability filter (published content page or bookable class) narrows them. No prior enumeration
    // of all tenants existed; every other read was by-id or by-slug.
    // #3888 — `addressLocality` narrows the candidate set to an exact (trimmed, ordinal-ignore-case)
    // match on the tenant's own free-text city field, so the catalog's location filter can be expressed
    // as a candidate-window predicate instead of a second full-table read.
    Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(
        int skip, int take, CancellationToken cancellationToken, string? addressLocality = null);

    // #3521 — the near-me query's candidate set: every Active tenant with a coordinate pair. Filtered at
    // this level (not just Active, but coordinate-non-null too) so the "a coordinate-less tenant is never
    // returned by near-me" invariant is enforced by construction here, not re-derived by every caller.
    // Radius narrowing and distance ordering happen in GetNearbyTenantsHandler — no PostGIS in this stack,
    // and the candidate count at this product's scale does not need a bounding-box predicate in SQL too.
    Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken cancellationToken);

    Task AddAsync(Tenant tenant, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
