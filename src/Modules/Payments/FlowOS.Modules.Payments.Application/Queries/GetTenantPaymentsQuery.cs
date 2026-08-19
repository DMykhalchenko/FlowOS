// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

public sealed record GetTenantPaymentsQuery(TenantId TenantId, PageRequest Page, PaymentStatus? Status = null);

public sealed class GetTenantPaymentsQueryHandler
{
    private readonly IPaymentRepository _repository;
    public GetTenantPaymentsQueryHandler(IPaymentRepository repository) => _repository = repository;

    public async Task<PagedResult<PaymentDto>> HandleAsync(GetTenantPaymentsQuery query, CancellationToken cancellationToken)
    {
        var total = await _repository.CountByTenantAsync(query.TenantId, query.Status, cancellationToken).ConfigureAwait(false);
        var payments = await _repository.GetByTenantAsync(query.TenantId, query.Status, query.Page.Skip, query.Page.PageSize, cancellationToken).ConfigureAwait(false);
        return PagedResult<PaymentDto>.From(payments.Select(PaymentDto.From).ToList(), total, query.Page);
    }
}
