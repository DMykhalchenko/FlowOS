// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Shop.Application.Queries;

public sealed record GetTenantOrdersQuery(TenantId TenantId, PageRequest Page);

public sealed class GetTenantOrdersQueryHandler
{
    private readonly IOrderRepository _repository;
    public GetTenantOrdersQueryHandler(IOrderRepository repository) => _repository = repository;

    public async Task<PagedResult<OrderDto>> HandleAsync(GetTenantOrdersQuery query, CancellationToken cancellationToken)
    {
        var total = await _repository.CountByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        var orders = await _repository.GetByTenantAsync(query.TenantId, query.Page.Skip, query.Page.PageSize, cancellationToken).ConfigureAwait(false);
        return PagedResult<OrderDto>.From(orders.Select(OrderDto.From).ToList(), total, query.Page);
    }
}
