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
    Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(int skip, int take, CancellationToken cancellationToken);

    Task AddAsync(Tenant tenant, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
