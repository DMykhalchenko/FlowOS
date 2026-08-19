// SPDX-License-Identifier: Apache-2.0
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

        payment.MarkPosChargeFailed(command.FailureCode, DateTimeOffset.UtcNow);
        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
