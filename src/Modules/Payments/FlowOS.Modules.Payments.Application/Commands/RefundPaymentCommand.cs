// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-069-A (#3419) ruling #5 — the manual-override typed path: a host attesting a refund happened via
// the provider's own back-office dashboard, out of band. No provider call is made. Distinct from
// SettleRefundCommand, which calls the real IRefundProvider. ActorId and ProviderTransactionReference are
// required so the attestation is auditable, per Payment.MarkRefundedManually.
public sealed record RefundPaymentCommand(
    TenantId TenantId, PaymentId PaymentId, string Reason, string ActorId, string ProviderTransactionReference);

public sealed class RefundPaymentHandler
{
    private readonly IPaymentRepository _repository;

    public RefundPaymentHandler(IPaymentRepository repository) => _repository = repository;

    public async Task HandleAsync(RefundPaymentCommand command, CancellationToken cancellationToken)
    {
        var payment = await _repository.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        payment.MarkRefundedManually(command.Reason, command.ActorId, command.ProviderTransactionReference, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
