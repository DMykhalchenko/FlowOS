// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// #7329 (A7) — the one place that closes a booking's «оплата очікується» item, shared by the handlers of the events that end the wait.
// A payment event names the booking only through its provider order reference ("booking-<guid>", with a ":retry:" suffix on a second
// attempt - BookingPaymentOrderId strips it), so the booking is read from that. Idempotent: closing a closed item changes nothing.
internal sealed class PaymentAwaitingResolver
{
    private readonly ResolveActionItemsHandler _resolve;
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly TimeProvider _time;

    public PaymentAwaitingResolver(
        ResolveActionItemsHandler resolve, IOrderRepository orders, IPaymentRepository payments, TimeProvider time)
    {
        _resolve = resolve;
        _orders = orders;
        _payments = payments;
        _time = time;
    }

    // Money landed against the order: the item closes as done - but only when the order is now SETTLED. A charge can cover part of
    // what is owed (a deposit), and the studio still has something to chase then.
    public async Task CloseIfSettledAsync(TenantId tenantId, string providerOrderRef, CancellationToken cancellationToken)
    {
        if (!BookingPaymentOrderId.TryParseBookingId(providerOrderRef, out var bookingId))
            return;

        var order = await _orders
            .FindBySubjectRefAsync(tenantId, BookingPaymentOrderId.For(bookingId), cancellationToken)
            .ConfigureAwait(false);
        if (order is null)
            return;

        var settlements = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        if (!order.IsSettled(settlements.Select(SettlementLine.From)))
            return;

        await CloseAsync(bookingId, asExpired: false, cancellationToken).ConfigureAwait(false);
    }

    // The wait ended without the money (the online attempt expired, the obligation was voided): the item closes as an informational
    // row that says so, not one that says the student paid.
    public Task CloseAsExpiredAsync(string providerOrderRef, CancellationToken cancellationToken) =>
        BookingPaymentOrderId.TryParseBookingId(providerOrderRef, out var bookingId)
            ? CloseAsync(bookingId, asExpired: true, cancellationToken)
            : Task.CompletedTask;

    public Task CloseBookingAsExpiredAsync(Guid bookingId, CancellationToken cancellationToken) =>
        CloseAsync(bookingId, asExpired: true, cancellationToken);

    private async Task CloseAsync(Guid bookingId, bool asExpired, CancellationToken cancellationToken) =>
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, bookingId, _time.GetUtcNow(), AsExpired: asExpired),
            cancellationToken).ConfigureAwait(false);
}
