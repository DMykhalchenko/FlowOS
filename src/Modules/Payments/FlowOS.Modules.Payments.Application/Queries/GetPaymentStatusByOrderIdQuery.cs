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
public sealed record GetPaymentStatusByOrderIdQuery(TenantId TenantId, string OrderId);

// Null status = no payment row for this order id. That is a real, expected answer, not an error: the
// checkout may have been abandoned before the provider ever created one.
public sealed record PaymentStatusView(PaymentStatus? Status, long AmountKopecks, string? FailureCode);

public sealed class GetPaymentStatusByOrderIdQueryHandler
{
    private readonly IPaymentRepository _payments;

    public GetPaymentStatusByOrderIdQueryHandler(IPaymentRepository payments) => _payments = payments;

    public async Task<PaymentStatusView> HandleAsync(GetPaymentStatusByOrderIdQuery query, CancellationToken cancellationToken)
    {
        var payment = await _payments.FindByOrderIdAsync(query.TenantId, query.OrderId, cancellationToken).ConfigureAwait(false);
        return payment is null
            ? new PaymentStatusView(null, 0, null)
            : new PaymentStatusView(payment.Status, payment.AmountKopecks, payment.FailureCode);
    }
}
