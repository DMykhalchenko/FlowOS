// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public sealed record GetStoredPaymentMethodsByClientQuery(TenantId TenantId, PaymentClientId ClientId);

public sealed class GetStoredPaymentMethodsByClientQueryHandler
{
    private readonly IStoredPaymentMethodRepository _repository;

    public GetStoredPaymentMethodsByClientQueryHandler(IStoredPaymentMethodRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<StoredPaymentMethodDto>> HandleAsync(
        GetStoredPaymentMethodsByClientQuery query, CancellationToken cancellationToken)
    {
        var methods = await _repository.GetByClientAsync(query.TenantId, query.ClientId, cancellationToken).ConfigureAwait(false);
        return methods.Select(StoredPaymentMethodDto.From).ToList();
    }
}
