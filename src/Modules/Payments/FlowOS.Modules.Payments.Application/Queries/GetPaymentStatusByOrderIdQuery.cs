using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

// #2982 — the status of one payment, addressed by the order id its checkout was created with.
//
// This exists for the moment a payer comes BACK from a hosted checkout. That redirect carries no
// authority: the student's own browser performs it, and it happens whether they paid, abandoned, or
// pressed back. The settlement arrives separately, server-to-server, on the provider's callback. So a
// return surface must ASK what the payment's state is rather than conclude one from the redirect —
// which is precisely what this query is for, and why it is allowed to answer "no payment record yet".
//
// ADR-0017 — OrderId here is the caller's opaque SUBJECT reference ("booking-<guid>"), which is how the
// booking side has always addressed this. It now resolves an Order and reads that order's settlement
// ledger rather than the one conflated row.
public sealed record GetPaymentStatusByOrderIdQuery(TenantId TenantId, string OrderId);

// Null status = no settlement row for this order. That is a real, expected answer, not an error: the
// checkout may have been abandoned before the provider ever created one — or the order may exist with
// nothing settled against it yet.
public sealed record PaymentStatusView(PaymentStatus? Status, long AmountKopecks, string? FailureCode);

public sealed class GetPaymentStatusByOrderIdQueryHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;

    public GetPaymentStatusByOrderIdQueryHandler(IPaymentRepository payments, IOrderRepository orders)
    {
        _payments = payments;
        _orders = orders;
    }

    public async Task<PaymentStatusView> HandleAsync(GetPaymentStatusByOrderIdQuery query, CancellationToken cancellationToken)
    {
        var order = await _orders.FindBySubjectRefAsync(query.TenantId, query.OrderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
            return new PaymentStatusView(null, 0, null);

        var settlements = await _payments.GetByOrderAsync(order.Id, query.TenantId, cancellationToken).ConfigureAwait(false);

        // A settled row outranks a later unsettled one: an order that was paid and then had a second
        // attempt opened against it is paid, and a caller asking "did this go through?" must not be told
        // "pending" by the newest row. With one row — every order in the tree before #3442 — this is the
        // row itself, unchanged.
        var reported = settlements.LastOrDefault(p => p.Status is PaymentStatus.Completed or PaymentStatus.Accepted)
                       ?? settlements.LastOrDefault();

        // An order with no settlement row at all still answers "nothing settled", but it can state what is
        // owed — the caller asked about money, and the amount due is the knowable part.
        return reported is null
            ? new PaymentStatusView(null, order.AmountDueKopecks, null)
            : new PaymentStatusView(reported.Status, reported.AmountKopecks, reported.FailureCode);
    }
}
