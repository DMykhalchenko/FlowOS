// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Shop.Application.Queries;

// The public storefront's read (#4765): a tenant's PUBLISHED catalogue only — IsAvailable == true.
// A discontinued/hidden product is admin-visible (GetAllTenantProductsQuery) but must never reach an
// anonymous visitor, so the filter lives in this handler rather than being left to the caller to apply.
public sealed record GetPublicProductsQuery(TenantId TenantId);

public sealed class GetPublicProductsQueryHandler
{
    private readonly IProductRepository _repository;

    public GetPublicProductsQueryHandler(IProductRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ProductDto>> HandleAsync(GetPublicProductsQuery query, CancellationToken cancellationToken)
    {
        var products = await _repository.GetAllByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return products.Where(p => p.IsAvailable).Select(ProductDto.From).ToList();
    }
}
