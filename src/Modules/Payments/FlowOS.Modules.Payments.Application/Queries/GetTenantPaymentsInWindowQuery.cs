// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

// The «Оплати» feed cell's source (#2479). A WINDOW, not a page: the cell shows a span of time —
// pending above «зараз», settled history below — and the operator narrows the span by date rather
// than paging an unbounded table (page-canon §6, the date-window law from #2473).
//
// Every status is returned: a payment's status is what decides its place on the axis and its next
// move (pending → Accept; settled → read-only), so filtering here would throw away the very fact
// the cell is built on.
//
// KIND is a different axis, and one kind is filtered (#5084). A SettlementKind.Refund row is a refund
// ATTEMPT (DEC-069-A/#3419) — created Pending and saved before the provider call — so it arrived here
// as a pending row and the cell offered it «Прийняти», an accept that the aggregate now refuses. That
// is a key offered and then refused, which page-canon §6b forbids and which this cell already applies
// once, one query down: #3638 drops the debt row whose «Записати» would be refused, and says plainly
// that removing an unusable key is not removing information.
//
// Nothing is lost by hiding the attempt. Per DEC-069-A ruling #1 the attempt never mutates the charge
// it reverses; the ORIGINAL row is what the host reads, and it flips RefundOwed → Refunded on its own.
// The refund a host cares about is that row, not the in-flight artifact against the same order.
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

        return payments
            .Where(p => p.Kind is not SettlementKind.Refund)
            .Select(PaymentDto.From)
            .ToList();
    }
}
