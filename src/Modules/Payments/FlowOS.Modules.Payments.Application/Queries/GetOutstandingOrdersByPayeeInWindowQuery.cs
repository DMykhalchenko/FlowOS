// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// #6293 — the Teacher facet's analog of GetOutstandingOrdersInWindowQuery: what THIS PAYEE is owed
// inside the window, cross-tenant by construction (a hoteling teacher's orders carry as many distinct
// TenantId values as studios they've taught at). Outstanding-ness is still derived, never stored
// (ADR-0017 / DEC-072), so this reads orders whole and asks each one's own settlement ledger, exactly
// like the tenant-scoped query — it only changes which orders are in scope.
public sealed record GetOutstandingOrdersByPayeeInWindowQuery(ConnectionOwner Payee, DateTimeOffset From, DateTimeOffset To);

public sealed class GetOutstandingOrdersByPayeeInWindowQueryHandler
{
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;

    public GetOutstandingOrdersByPayeeInWindowQueryHandler(IOrderRepository orders, IPaymentRepository payments)
    {
        _orders = orders;
        _payments = payments;
    }

    public async Task<IReadOnlyList<OutstandingOrderDto>> HandleAsync(
        GetOutstandingOrdersByPayeeInWindowQuery query, CancellationToken cancellationToken)
    {
        var orders = await _orders
            .GetByPayeeInWindowAsync(query.Payee, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        var outstanding = new List<OutstandingOrderDto>();

        foreach (var order in orders)
        {
            // #9386 — the host took this debt off its list with «Прибрати»: the order still owes the money, the list stops asking.
            if (order.HostHiddenAt is not null)
                continue;

            // Each order's OWN TenantId, not a single query-level tenant: that is the whole point of a
            // payee-scoped read — one payee's orders span as many tenants as studios they've hotelled at.
            var settlements = await _payments
                .GetByOrderAsync(order.Id, order.TenantId, cancellationToken)
                .ConfigureAwait(false);

            var lines = settlements.Select(SettlementLine.From).ToList();
            var remaining = order.OutstandingKopecks(lines);
            if (remaining <= 0)
                continue;

            var displayName = settlements
                .Select(s => s.ClientDisplayName)
                .Append(order.ClientDisplayName)
                .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));

            var inFlight = settlements.Any(s =>
                s.Status is PaymentStatus.Pending
                && s.Kind is SettlementKind.Charge or SettlementKind.Cash
                          or SettlementKind.Comp or SettlementKind.WriteOff);

            outstanding.Add(new OutstandingOrderDto(
                order.Id.Value,
                order.CurrentSubjectRef,
                order.ClientId.Value,
                order.Description,
                order.AmountDueKopecks,
                order.AmountDueKopecks - remaining,
                remaining,
                order.CreatedAt,
                displayName,
                inFlight,
                order.ClientId.Kind,
                order.TenantId.Value,
                order.ReminderRefusal(lines) is null));
        }

        return outstanding;
    }
}
