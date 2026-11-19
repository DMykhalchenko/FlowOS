// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using Microsoft.Extensions.Logging;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #9386 — the host takes an unpaid order off «Оплати → Потребує дії» WITHOUT recording a payment that did not happen: the obligation it named
// is gone (a test class, a class that no longer matters). It is Order.Void under a reason of its own, so the balance reads zero and the row leaves
// every debt list; nothing is recorded as received and nothing is written off as forgiven.
//
// Refused once money is collected against the order (Order.Void: payment.order_has_settlements) — a debt that was part-paid is a real one, and its
// rest is accepted or refunded, not dismissed. The tenant comes from the signed-in session and the acting party must be the order's payee (INV-PAY-040).
public sealed record DismissUnpaidOrderCommand(TenantId TenantId, ConnectionOwner ActingParty, OrderId OrderId);

public sealed class DismissUnpaidOrderHandler
{
    public const string ReasonCode = "host.dismissed";

    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly TimeProvider _clock;
    private readonly ILogger<DismissUnpaidOrderHandler>? _logger;

    public DismissUnpaidOrderHandler(IOrderRepository orders, IPaymentRepository payments, TimeProvider clock, ILogger<DismissUnpaidOrderHandler>? logger = null)
    {
        _logger = logger;
        _orders = orders;
        _payments = payments;
        _clock = clock;
    }

    public async Task HandleAsync(DismissUnpaidOrderCommand command, CancellationToken cancellationToken)
    {
        // The refusal below is a decision over the order's ledger: a payment landing a moment before must be seen, so take the order's lock first (ADR-0029).
        await _orders.LockOrderAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);

        var order = await _orders.FindAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotFoundForRefund);

        order.EnsureActedOnBy(command.ActingParty);

        var settlements = await _payments.GetByOrderAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
        order.Void(settlements.Select(SettlementLine.From), ReasonCode, _clock.GetUtcNow());

        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // #10905 — a void decision over an order; a payment attempt still Pending on it (an online or terminal checkout in flight) is not refused by Order.Void.
        _logger?.LogInformation(
            "Order {OrderId} (tenant {TenantId}) dismissed by {ActingParty} ({Reason}); {PendingAttempts} payment attempt(s) still Pending on it.",
            command.OrderId, command.TenantId.Value, command.ActingParty, ReasonCode, settlements.Count(p => p.Status is PaymentStatus.Pending));
    }
}
