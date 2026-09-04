// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #2872 — check.php reported the in-person charge did not succeed (declined / cancelled at the terminal).
// Idempotent at the aggregate.
public sealed record MarkPosChargeFailedCommand(TenantId TenantId, PaymentId PaymentId, string FailureCode);

public sealed class MarkPosChargeFailedHandler
{
    private readonly IPaymentRepository _payments;

    public MarkPosChargeFailedHandler(IPaymentRepository payments) => _payments = payments;

    public async Task HandleAsync(MarkPosChargeFailedCommand command, CancellationToken cancellationToken)
    {
        var payment = await _payments.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        var now = DateTimeOffset.UtcNow;
        payment.MarkPosChargeFailed(command.FailureCode, now);

        // #5064 — Payment now carries an xmin concurrency token: PaymentExpiryWorker (or another
        // authoritative writer) can settle this exact row between our read above and this write.
        // MarkPosChargeFailed is already idempotent (a repeat check.php result on an already-settled
        // charge is a no-op), so a lost race reloads and reapplies once.
        if (!await _payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
        {
            var reloaded = await _payments.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("payment.not_found");

            reloaded.MarkPosChargeFailed(command.FailureCode, now);

            if (!await _payments.TrySaveConcurrentlyAsync(reloaded, cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);
        }
    }
}
