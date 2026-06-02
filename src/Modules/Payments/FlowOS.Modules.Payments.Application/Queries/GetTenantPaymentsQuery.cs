using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

public sealed record GetTenantPaymentsQuery(TenantId TenantId, PaymentStatus? Status = null);

public sealed class GetTenantPaymentsQueryHandler
{
    private readonly IPaymentRepository _repository;
    public GetTenantPaymentsQueryHandler(IPaymentRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PaymentDto>> HandleAsync(GetTenantPaymentsQuery query, CancellationToken cancellationToken)
    {
        var payments = await _repository.GetByTenantAsync(query.TenantId, query.Status, cancellationToken).ConfigureAwait(false);
        return payments.Select(PaymentDto.From).ToList();
    }
}
