// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Shop.Application.Queries;

public sealed record GetTenantProductsQuery(TenantId TenantId, PageRequest Page);

public sealed class GetTenantProductsQueryHandler
{
    private readonly IProductRepository _repository;
    public GetTenantProductsQueryHandler(IProductRepository repository) => _repository = repository;

    public async Task<PagedResult<ProductDto>> HandleAsync(GetTenantProductsQuery query, CancellationToken cancellationToken)
    {
        var total = await _repository.CountByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        var items = await _repository.GetByTenantAsync(query.TenantId, query.Page.Skip, query.Page.PageSize, cancellationToken).ConfigureAwait(false);
        return PagedResult<ProductDto>.From(items.Select(ProductDto.From).ToList(), total, query.Page);
    }
}
