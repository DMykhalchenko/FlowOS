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
    private readonly ILogger<PaymentAwaitingResolver> _logger;

    public PaymentAwaitingResolver(
        ResolveActionItemsHandler resolve, IOrderRepository orders, IPaymentRepository payments, TimeProvider time, ILogger<PaymentAwaitingResolver> logger)
    {
        _resolve = resolve;
        _orders = orders;
        _payments = payments;
        _time = time;
        _logger = logger;
    }

    // Money landed against the order: the item closes as done - but only when the order is now SETTLED. A charge can cover part of
    // what is owed (a deposit), and the studio still has something to chase then.
    public async Task CloseIfSettledAsync(TenantId tenantId, string providerOrderRef, CancellationToken cancellationToken)
    {
        // Not a booking's reference (a membership or a shop payment): ordinary traffic for this handler, said at Debug only.
        if (!BookingPaymentOrderId.TryParseBookingId(providerOrderRef, out var bookingId))
        {
            _logger.LogDebug("Payment awaiting: the reference of a payment is not a booking's, nothing to close (tenant {TenantId})", tenantId.Value);
            return;
        }

        var order = await _orders
            .FindBySubjectRefAsync(tenantId, BookingPaymentOrderId.For(bookingId), cancellationToken)
            .ConfigureAwait(false);
        if (order is null)
        {
            // #11179 — a payment names a booking and no order carries it: the item cannot be closed from here and nothing else will say so.
            _logger.LogWarning("Payment awaiting: a payment names booking {BookingId} but no order of tenant {TenantId} carries it; the item is left as it is", bookingId, tenantId.Value);
            return;
        }

        var settlements = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        var lines = settlements.Select(SettlementLine.From).ToList();
        if (!order.IsSettled(lines))
        {
            // A part payment is ordinary and the item rightly stays; saying how much is what makes a payer's «I paid» checkable against the order (#11179).
            _logger.LogInformation(
                "Payment awaiting: booking {BookingId} (order {OrderId}) is not settled yet — {Outstanding} kopecks outstanding over {Payments} payment row(s); the item stays open",
                bookingId, order.Id, order.OutstandingKopecks(lines), lines.Count);
            return;
        }

        await CloseAsync(bookingId, asExpired: false, cancellationToken).ConfigureAwait(false);
    }

    // The obligation was voided (its booking was cancelled before anything was collected, which is also what releasing the seat on a
    // lapsed attempt does): the wait ended without the money, so the item closes as an informational row, not one that says the student
    // paid. A lapsed ATTEMPT does not close it: an attempt is not the debt, and where the seat is held the debt stands.
    public Task CloseBookingAsExpiredAsync(Guid bookingId, CancellationToken cancellationToken) =>
        CloseAsync(bookingId, asExpired: true, cancellationToken);

    private async Task CloseAsync(Guid bookingId, bool asExpired, CancellationToken cancellationToken) =>
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, bookingId, _time.GetUtcNow(), AsExpired: asExpired),
            cancellationToken).ConfigureAwait(false);
}
