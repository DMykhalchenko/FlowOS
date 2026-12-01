// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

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

        // D52-X17 (#11261) — once the host has kept a late payment («Зарахувати»), the failed attempt of the SAME order is history of how it got there, not a failure to read: «Оплата не вдалася» leaves the list and the
        // payment stands as an ordinary row. Read through the order, since the attempts under it are siblings (ADR-0017); only for the few Failed rows of the window, one read each.
        var creditedOrders = new HashSet<OrderId>();
        foreach (var failedOrderId in payments.Where(p => p.Status == PaymentStatus.Failed).Select(p => p.OrderId).Distinct())
        {
            var siblings = await _repository.GetByOrderAsync(failedOrderId, query.TenantId, cancellationToken).ConfigureAwait(false);
            if (siblings.Any(s => s.CreditedAt is not null))
                creditedOrders.Add(failedOrderId);
        }

        var shown = payments
            .Where(p => p.Kind is not SettlementKind.Refund)
            .Where(p => !(p.Status == PaymentStatus.Failed && creditedOrders.Contains(p.OrderId)))
            .ToList();

        var dtos = new List<PaymentDto>(shown.Count);
        foreach (var payment in shown)
            dtos.Add(await PaymentDto.FromAsync(payment, _repository, cancellationToken).ConfigureAwait(false));

        return dtos;
    }
}
