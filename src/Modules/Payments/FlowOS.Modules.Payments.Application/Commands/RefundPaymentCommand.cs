// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-069-A (#3419) ruling #5 — the manual-override typed path: a host attesting a refund happened via
// the provider's own back-office dashboard, out of band. No provider call is made. Distinct from
// SettleRefundCommand, which calls the real IRefundProvider. ActorId and ProviderTransactionReference are
// required so the attestation is auditable, per Payment.MarkRefundedManually.
public sealed record RefundPaymentCommand(
    TenantId TenantId, ConnectionOwner ActingParty, PaymentId PaymentId, string Reason, string ActorId, string ProviderTransactionReference);

public sealed class RefundPaymentHandler
{
    private readonly IPaymentRepository _repository;
    private readonly IOrderRepository _orders;

    public RefundPaymentHandler(IPaymentRepository repository, IOrderRepository orders)
    {
        _repository = repository;
        _orders = orders;
    }

    public async Task HandleAsync(RefundPaymentCommand command, CancellationToken cancellationToken)
    {
        var payment = await _repository.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        // INV-PAY-040 (#9066) — only the payee attests a refund of its own money.
        var order = await _orders.FindAsync(payment.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotFoundForRefund);
        order.EnsureActedOnBy(command.ActingParty);

        var settlements = await _repository.GetByOrderAsync(payment.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
        await RefundAttestation.AttestAsync(
            _repository, payment, settlements, command.Reason, command.ActorId, command.ProviderTransactionReference, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);

        // #5064 — a host attesting a refund is a human assertion about a row they are looking at RIGHT
        // NOW, same reasoning as AcceptPaymentHandler: a lost race against another writer surfaces rather
        // than silently replaying the attestation against state they have not seen.
        if (!await _repository.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);
    }
}
