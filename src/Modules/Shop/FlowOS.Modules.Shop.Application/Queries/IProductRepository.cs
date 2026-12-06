// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Queries;

public interface IProductRepository
{
    Task<Product?> FindAsync(ProductId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Product>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken);
    // The whole catalogue, unpaged (#2512). The «Товари» cell has no time to window by — a product carries
    // no timestamp at all — so what bounds it is the catalogue itself. Deliberately not "paged with a big
    // page size": a cap that silently drops the 21st product is not a bound, it is a lie.
    Task<IReadOnlyList<Product>> GetAllByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);

    // D52-X66 (#12216) — what counts against the free plan's product limit: products on sale. A discontinued one is off the shelf and takes no place.
    Task<int> CountAvailableByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task AddAsync(Product product, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
