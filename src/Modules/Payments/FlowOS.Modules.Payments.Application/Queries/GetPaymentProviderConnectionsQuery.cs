// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Payments.Application.Queries;

public sealed record GetPaymentProviderConnectionsQuery(TenantId TenantId);

public sealed class GetPaymentProviderConnectionsQueryHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    public GetPaymentProviderConnectionsQueryHandler(IPaymentProviderConnectionRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PaymentProviderConnectionDto>> HandleAsync(GetPaymentProviderConnectionsQuery query, CancellationToken cancellationToken)
    {
        var connections = await _repository.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return connections.Select(PaymentProviderConnectionDto.From).ToList();
    }
}
