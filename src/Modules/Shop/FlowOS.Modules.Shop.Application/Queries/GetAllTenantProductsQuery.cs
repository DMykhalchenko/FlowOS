// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Shop.Application.Queries;

// The read behind the «Товари» feed cell (#2512, epic #2473): the tenant's whole catalogue, UNPAGED.
// A product has no timestamp, so the cell has no window to bound it — the catalogue itself is the bound
// (page-canon §6 requires a cell with no time axis to say what orders and bounds it instead). The paged
// GetTenantProductsQuery survives for callers that genuinely page.
public sealed record GetAllTenantProductsQuery(TenantId TenantId);

public sealed class GetAllTenantProductsQueryHandler
{
    private readonly IProductRepository _repository;

    public GetAllTenantProductsQueryHandler(IProductRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ProductDto>> HandleAsync(GetAllTenantProductsQuery query, CancellationToken cancellationToken)
    {
        var products = await _repository.GetAllByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return products.Select(ProductDto.From).ToList();
    }
}
