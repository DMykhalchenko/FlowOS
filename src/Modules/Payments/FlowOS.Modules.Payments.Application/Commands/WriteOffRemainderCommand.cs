// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-430 (#12087) — the payee agrees that nothing more is owed on an order it has collected part of: one WriteOff row for exactly what the order
// still owes, accepted at once, so the order reads settled, its debt leaves every list and its pay key is no longer offered. Nothing is received.
//
// Not Order.Void (DismissUnpaidOrderCommand): a part-paid order is a real one, and voiding it would turn the money already taken into money owed
// back (#9386). Not RecordComp: a comp waives the whole amount due, and is the statement that the class was free, which this is not.
//
// Refused while an online or terminal attempt on the order can still settle (DEC-150): the write-off would make that money an overpayment.
// The acting party must be the order's payee (INV-PAY-040).
public sealed record WriteOffRemainderCommand(TenantId TenantId, ConnectionOwner ActingParty, OrderId OrderId, PlatformActorId? ConfirmedBy = null);

public sealed class WriteOffRemainderHandler
{
    public const string Method = "write_off";

    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly TimeProvider _clock;
    private readonly ILogger<WriteOffRemainderHandler>? _logger;

    public WriteOffRemainderHandler(IOrderRepository orders, IPaymentRepository payments, TimeProvider clock, ILogger<WriteOffRemainderHandler>? logger = null)
    {
        _orders = orders;
        _payments = payments;
        _clock = clock;
        _logger = logger;
    }

    public async Task<PaymentId> HandleAsync(WriteOffRemainderCommand command, CancellationToken cancellationToken)
    {
        // The amount is a decision over the order's ledger: a payment landing a moment before must be seen, so take the order's lock first (ADR-0029).
        await _orders.LockOrderAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);

        var order = await _orders.FindAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotFound);

        order.EnsureActedOnBy(command.ActingParty);

        if (order.IsVoided)
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderVoided);

        var settlements = await _payments.GetByOrderAsync(order.Id, command.TenantId, cancellationToken).ConfigureAwait(false);

        if (settlements.Any(p => p.Status is PaymentStatus.Pending && p.Kind is SettlementKind.Charge or SettlementKind.Cash))
            throw new InvalidOperationException(DomainErrorCodes.Payment.CheckoutStillOpen);

        var remaining = order.OutstandingKopecks(settlements.Select(SettlementLine.From));
        if (remaining <= 0)
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderAlreadySettled);

        var subjectRef = order.CurrentSubjectRef;
        var holder = await _payments.FindByProviderOrderRefAsync(command.TenantId, subjectRef, cancellationToken).ConfigureAwait(false);
        var providerOrderRef = holder is null
            ? subjectRef
            : LiqPayAttemptReference.DeskRef(subjectRef, settlements.Count(p => LiqPayAttemptReference.IsDeskRefUnder(p.ProviderOrderRef, subjectRef)));

        var payment = Payment.Create(
            command.TenantId,
            order.Id,
            order.ClientId,
            providerOrderRef,
            remaining,
            order.Description,
            SettlementKind.WriteOff,
            order.ClientDisplayName);

        payment.Accept(Method, _clock.GetUtcNow(), command.ConfirmedBy);

        await _payments.AddAsync(payment, cancellationToken).ConfigureAwait(false);

        // A double tap past the lock chooses the same reference; the loser trips uq_payments_tenant_order_id and gets the sequential answer (#4671).
        if (!await _payments.TrySaveChangesAsync(payment, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderAlreadyRecorded);

        _logger?.LogInformation(
            "Order {OrderId} (tenant {TenantId}): remainder of {Amount} kopecks written off by {ActingParty} as payment {PaymentId} (ref {ProviderOrderRef}).",
            order.Id, command.TenantId.Value, remaining, command.ActingParty, payment.Id, providerOrderRef);

        return payment.Id;
    }
}
