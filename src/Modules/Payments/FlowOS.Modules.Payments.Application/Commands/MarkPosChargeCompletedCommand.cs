// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #2872 — check.php confirmed the in-person charge; record the bank reference and settle the Payment.
// Idempotent at the aggregate (a repeated poll on an already-settled charge is a no-op).
public sealed record MarkPosChargeCompletedCommand(TenantId TenantId, PaymentId PaymentId, string BankReference);

public sealed class MarkPosChargeCompletedHandler
{
    private readonly IPaymentRepository _payments;

    public MarkPosChargeCompletedHandler(IPaymentRepository payments) => _payments = payments;

    public async Task HandleAsync(MarkPosChargeCompletedCommand command, CancellationToken cancellationToken)
    {
        var payment = await _payments.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        payment.MarkPosChargeCompleted(command.BankReference, DateTimeOffset.UtcNow);
        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
