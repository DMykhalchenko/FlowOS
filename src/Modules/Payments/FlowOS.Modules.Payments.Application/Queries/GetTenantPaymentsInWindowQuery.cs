// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Payments.Application.Queries;

// The «Оплати» feed cell's source (#2479). A WINDOW, not a page: the cell shows a span of time —
// pending above «зараз», settled history below — and the operator narrows the span by date rather
// than paging an unbounded table (page-canon §6, the date-window law from #2473).
//
// Every status is returned: a payment's status is what decides its place on the axis and its next
// move (pending → Accept; settled → read-only), so filtering here would throw away the very fact
// the cell is built on.
public sealed record GetTenantPaymentsInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetTenantPaymentsInWindowQueryHandler
{
    private readonly IPaymentRepository _repository;

    public GetTenantPaymentsInWindowQueryHandler(IPaymentRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PaymentDto>> HandleAsync(
        GetTenantPaymentsInWindowQuery query, CancellationToken cancellationToken)
    {
        var payments = await _repository
            .GetByTenantInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return payments.Select(PaymentDto.From).ToList();
    }
}
