// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// #6293 — the Teacher facet's analog of GetOverSettledOrdersQuery: every order THIS PAYEE has been
// paid TWICE on. Unbounded by time like its tenant-scoped twin, for the same reason (a credit sitting
// undetected in the ledger does not become less real for being old), and cross-tenant for the same
// reason GetOutstandingOrdersByPayeeInWindowQuery is: one payee, many studios.
public sealed record GetOverSettledOrdersByPayeeQuery(ConnectionOwner Payee);

public sealed class GetOverSettledOrdersByPayeeQueryHandler
{
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;

    public GetOverSettledOrdersByPayeeQueryHandler(IOrderRepository orders, IPaymentRepository payments)
    {
        _orders = orders;
        _payments = payments;
    }

    public async Task<IReadOnlyList<OverSettledOrderDto>> HandleAsync(
        GetOverSettledOrdersByPayeeQuery query, CancellationToken cancellationToken)
    {
        var orders = await _orders.GetByPayeeAsync(query.Payee, cancellationToken).ConfigureAwait(false);

        var overSettled = new List<OverSettledOrderDto>();

        foreach (var order in orders)
        {
            var settlements = await _payments
                .GetByOrderAsync(order.Id, order.TenantId, cancellationToken)
                .ConfigureAwait(false);

            var lines = settlements.Select(SettlementLine.From).ToList();
            var remaining = order.OutstandingKopecks(lines);
            if (remaining >= 0)
                continue;

            var displayName = settlements
                .Select(s => s.ClientDisplayName)
                .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));

            overSettled.Add(new OverSettledOrderDto(
                order.Id.Value,
                order.CurrentSubjectRef,
                order.ClientId.Value,
                order.Description,
                order.AmountDueKopecks,
                order.AmountDueKopecks - remaining,
                remaining,
                order.CreatedAt,
                displayName,
                order.TenantId.Value));
        }

        return overSettled;
    }
}
