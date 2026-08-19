// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// Deliberately has no caller yet in src/Web — the "revoke a saved card" UI + endpoint is #2364,
// a scoped follow-up (this handler's shape is ratified by DEC-067; only its entry point is pending).
public sealed record RevokeStoredPaymentMethodCommand(StoredPaymentMethodId Id, TenantId TenantId, PaymentClientId ClientId);

public sealed class RevokeStoredPaymentMethodHandler
{
    private readonly IStoredPaymentMethodRepository _repository;

    public RevokeStoredPaymentMethodHandler(IStoredPaymentMethodRepository repository) => _repository = repository;

    public async Task HandleAsync(RevokeStoredPaymentMethodCommand command, CancellationToken cancellationToken)
    {
        var method = await _repository.FindAsync(command.Id, command.TenantId, cancellationToken).ConfigureAwait(false);

        // Same tenant but a different client's method: reported identically to "not found" (INV-PAY-005)
        // so a caller can never distinguish "doesn't exist" from "exists but isn't yours".
        if (method is null || method.ClientId != command.ClientId)
            throw new InvalidOperationException(DomainErrorCodes.Payment.StoredMethodNotFound);

        method.Revoke(DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
