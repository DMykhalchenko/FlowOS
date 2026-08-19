// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public sealed record GetPaymentProviderConnectionQuery(TenantId TenantId, PaymentProvider Provider);

public sealed class GetPaymentProviderConnectionQueryHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    public GetPaymentProviderConnectionQueryHandler(IPaymentProviderConnectionRepository repository) => _repository = repository;

    public async Task<PaymentProviderConnectionDto?> HandleAsync(GetPaymentProviderConnectionQuery query, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(query.TenantId, query.Provider, cancellationToken).ConfigureAwait(false);
        return connection is null ? null : PaymentProviderConnectionDto.From(connection);
    }
}
