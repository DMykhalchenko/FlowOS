// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record RotatePaymentProviderCredentialCommand(TenantId TenantId, PaymentProvider Provider, string NewPlaintextCredential);

public sealed class RotatePaymentProviderCredentialHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    private readonly ICredentialEncryptionService _encryption;
    private readonly IPaymentRepository _payments;

    public RotatePaymentProviderCredentialHandler(
        IPaymentProviderConnectionRepository repository, ICredentialEncryptionService encryption, IPaymentRepository payments)
    {
        _repository = repository;
        _encryption = encryption;
        _payments = payments;
    }

    public async Task HandleAsync(RotatePaymentProviderCredentialCommand command, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(command.TenantId, command.Provider, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.provider_not_connected");

        // INV-PAY-012: rotating mid-flight would break signature verification for a callback still in
        // transit (it resolves the credential fresh at verification time). Scoped to THIS provider
        // (#4073): a pending payment under a different provider has no dependency on this one's credential.
        var pendingCount = await _payments.CountByTenantAndProviderAsync(command.TenantId, command.Provider, PaymentStatus.Pending, cancellationToken).ConfigureAwait(false);
        if (pendingCount > 0)
            throw new InvalidOperationException("payment.provider_disconnect_blocked_pending_payments");

        var ciphertext = _encryption.Encrypt(command.NewPlaintextCredential, command.TenantId);
        connection.RotateCredential(new ProviderCredential(ciphertext), DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
