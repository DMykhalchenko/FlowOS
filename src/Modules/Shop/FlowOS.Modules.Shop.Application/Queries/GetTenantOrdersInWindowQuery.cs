// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Shop.Application.Queries;

// The read behind the «Замовлення» feed cell (#2520, epic #2473): every order placed in [From, To], ANY
// status, newest first. Status is not filtered — it is what places the row on the cell's axis (pending
// above «зараз», confirmed and cancelled below), the same law «Оплати» carries.
public sealed record GetTenantOrdersInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetTenantOrdersInWindowQueryHandler
{
    private readonly IOrderRepository _repository;

    public GetTenantOrdersInWindowQueryHandler(IOrderRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<OrderDto>> HandleAsync(GetTenantOrdersInWindowQuery query, CancellationToken cancellationToken)
    {
        var orders = await _repository
            .GetInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return orders.Select(OrderDto.From).ToList();
    }
}
