// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public sealed record GetHasActiveStoredPaymentMethodQuery(TenantId TenantId, PaymentClientId ClientId);

public sealed class GetHasActiveStoredPaymentMethodQueryHandler
{
    private readonly IStoredPaymentMethodRepository _repository;

    public GetHasActiveStoredPaymentMethodQueryHandler(IStoredPaymentMethodRepository repository) => _repository = repository;

    public Task<bool> HandleAsync(GetHasActiveStoredPaymentMethodQuery query, CancellationToken cancellationToken)
        => _repository.HasActiveMethodAsync(query.TenantId, query.ClientId, cancellationToken);
}
