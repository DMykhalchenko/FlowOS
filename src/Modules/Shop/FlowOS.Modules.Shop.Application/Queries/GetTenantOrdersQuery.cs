using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Shop.Application.Queries;

public sealed record GetTenantOrdersQuery(TenantId TenantId);

public sealed class GetTenantOrdersQueryHandler
{
    private readonly IOrderRepository _repository;
    public GetTenantOrdersQueryHandler(IOrderRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<OrderDto>> HandleAsync(GetTenantOrdersQuery query, CancellationToken cancellationToken)
    {
        var orders = await _repository.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return orders.Select(OrderDto.From).ToList();
    }
}
