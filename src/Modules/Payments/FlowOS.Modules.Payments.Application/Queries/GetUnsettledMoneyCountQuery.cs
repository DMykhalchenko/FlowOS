// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Payments.Application.Queries;

// The Payments half of the «Оплати» ring badge (#5952): everything in this module's ledger that still
// asks a human for something, as ONE number, because the cell is one list.
//
// Three kinds, and the cell shows all three above «зараз»:
//   • a payment still `Pending` or `RefundOwed` — an attempt to Accept, or money owed back that a human
//     settles by hand (DEC-069);
//   • an order still OWED on — a debt (#3478), minus the ones whose settlement is already in flight,
//     since the cell drops those rows in favour of the Pending payment it already counted (#3638);
//   • an order collected TWICE — a credit to return (#4904).
//
// The fourth kind the cell merges, rent the studio is owed, belongs to Leasing and is counted there;
// the Web layer adds the two, because composing across modules is the composition root's job.
//
// Counted, never loaded: the cell's own read resolves client names per row and the ring must trigger
// none of it (#5942's constraint).
public sealed record GetUnsettledMoneyCountQuery(TenantId TenantId);

public sealed class GetUnsettledMoneyCountQueryHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;

    public GetUnsettledMoneyCountQueryHandler(IPaymentRepository payments, IOrderRepository orders)
    {
        _payments = payments;
        _orders = orders;
    }

    public async Task<int> HandleAsync(GetUnsettledMoneyCountQuery query, CancellationToken cancellationToken)
    {
        var payments = await _payments.CountUnsettledAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        var orders = await _orders.CountOutstandingAsync(query.TenantId, cancellationToken).ConfigureAwait(false);

        return payments + orders.Outstanding + orders.OverSettled;
    }
}
