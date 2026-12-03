// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// D52-X17 / #11261 — «Зарахувати»: the host keeps a payment that arrived after a refusal (RefundOwed, LateSettlementAfterFailure) instead of refunding it. This handler is the PAYMENT's half: only the payee may keep its own money
// (INV-PAY-040), and a lost race against another writer surfaces rather than replaying an attestation the host has not seen (the rule of RefundPaymentHandler). What the order's subject needs — a live booking, a membership — is
// checked by the Web composition BEFORE this runs, because Payments does not know what a subject ref means.
public sealed record CreditLateSettlementCommand(TenantId TenantId, ConnectionOwner ActingParty, PaymentId PaymentId, PlatformActorId? ConfirmedBy = null);

public sealed class CreditLateSettlementHandler
{
    private readonly IPaymentRepository _repository;
    private readonly IOrderRepository _orders;
    private readonly TimeProvider _clock;

    public CreditLateSettlementHandler(IPaymentRepository repository, IOrderRepository orders, TimeProvider? clock = null)
    {
        _repository = repository;
        _orders = orders;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(CreditLateSettlementCommand command, CancellationToken cancellationToken)
    {
        var payment = await _repository.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        var order = await _orders.FindAsync(payment.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotFoundForRefund);
        order.EnsureActedOnBy(command.ActingParty);

        var settlements = await _repository.GetByOrderAsync(payment.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
        payment.CreditLateSettlement(_clock.GetUtcNow(), settlements, command.ConfirmedBy);

        if (!await _repository.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);
    }
}
