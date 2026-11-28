// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

// #11704 (INV-PAY-040, owner 28.11) — an order's money belongs to its payee: only they act on it and only they are told about it. When the payee is a practitioner (a renter's class in a studio's hall,
// whose order carries the studio's tenant), it is none of the studio's: its host gets no letter and the space no «Потребує дії» row; the practitioner gets both. The one place that question is asked.
public static class PractitionerMoney
{
    public static PlatformActorId? PayeeOf(Order? order) =>
        order?.Payee is { Kind: ConnectionOwnerKind.Practitioner } payee ? new PlatformActorId(payee.Id) : null;

    // An order or a payment that is not found answers «no practitioner»: the money is then the studio's, as every order's was before there was a second kind of payee.
    public static async Task<PlatformActorId?> PayeeOfOrderAsync(IOrderRepository orders, TenantId tenantId, OrderId orderId, CancellationToken cancellationToken) =>
        PayeeOf(await orders.FindAsync(orderId, tenantId, cancellationToken).ConfigureAwait(false));

    public static async Task<PlatformActorId?> PayeeOfPaymentAsync(
        IPaymentRepository payments, IOrderRepository orders, TenantId tenantId, PaymentId paymentId, CancellationToken cancellationToken)
    {
        var payment = await payments.FindAsync(paymentId, tenantId, cancellationToken).ConfigureAwait(false);
        return payment is null ? null : await PayeeOfOrderAsync(orders, tenantId, payment.OrderId, cancellationToken).ConfigureAwait(false);
    }

    // Whose «Потребує дії» row it is: the practitioner payee's own, or the space's.
    public static ActionItemRecipient RecipientOf(TenantId tenantId, PlatformActorId? practitioner) =>
        practitioner is { } payee ? ActionItemRecipient.From(RecipientRef.ForActor(payee.Value)) : ActionItemRecipient.ForSpace(tenantId);

    // The page the terminal hands the phone back to reads the payment as the signed-in studio's (frozen without a board, D52-R2): a practitioner would be told it is not found, so their handoff names no return address.
    public static string? TerminalReturnUrlBase(ConnectionOwner acting, string? returnUrlBase) =>
        acting.Kind == ConnectionOwnerKind.Practitioner ? null : returnUrlBase;

    // INV-PAY-040 — whom the signed-in person acts as on an order's money: the practitioner payee only when it is that very person, else the studio, which the domain refuses on a practitioner's order.
    public static ConnectionOwner ActingParty(TenantId tenantId, Order? order, PlatformActorId? signedIn) =>
        order is not null && PayeeOf(order) is { } payee && payee == signedIn ? order.Payee : ConnectionOwner.Studio(tenantId);
}
