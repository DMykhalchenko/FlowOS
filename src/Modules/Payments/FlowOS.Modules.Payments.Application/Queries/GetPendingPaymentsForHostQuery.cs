// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

public sealed record GetPendingPaymentsForHostQuery(TenantId TenantId, int Skip = 0, int Take = 50);

public sealed class GetPendingPaymentsForHostQueryHandler
{
    private readonly IPaymentRepository _repository;

    public GetPendingPaymentsForHostQueryHandler(IPaymentRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PaymentDto>> HandleAsync(GetPendingPaymentsForHostQuery query, CancellationToken cancellationToken)
    {
        var payments = await _repository
            .GetByTenantAsync(query.TenantId, PaymentStatus.Pending, query.Skip, query.Take, cancellationToken)
            .ConfigureAwait(false);

        return payments.Select(PaymentDto.From).ToList();
    }
}
