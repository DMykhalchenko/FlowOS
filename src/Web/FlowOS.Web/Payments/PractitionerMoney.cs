// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

// #11704 (INV-PAY-040, owner 28.11) — an order's money belongs to its payee: only they act on it and only they are told about it. When the payee is a practitioner (a renter's class in a studio's hall,
// whose order carries the studio's tenant), it is none of the studio's: its host gets no letter and the space no «Потребує дії» row. The one place that question is asked.
public static class PractitionerMoney
{
    public static PlatformActorId? PayeeOf(Order? order) =>
        order?.Payee is { Kind: ConnectionOwnerKind.Practitioner } payee ? new PlatformActorId(payee.Id) : null;

    // An order or a payment that is not found answers false: the row is then the studio's, as every order's was before there was a second kind of payee.
    public static async Task<bool> IsOfOrderAsync(IOrderRepository orders, TenantId tenantId, OrderId orderId, CancellationToken cancellationToken) =>
        PayeeOf(await orders.FindAsync(orderId, tenantId, cancellationToken).ConfigureAwait(false)) is not null;

    public static async Task<bool> IsOfPaymentAsync(
        IPaymentRepository payments, IOrderRepository orders, TenantId tenantId, PaymentId paymentId, CancellationToken cancellationToken)
    {
        var payment = await payments.FindAsync(paymentId, tenantId, cancellationToken).ConfigureAwait(false);
        return payment is not null && await IsOfOrderAsync(orders, tenantId, payment.OrderId, cancellationToken).ConfigureAwait(false);
    }
}
