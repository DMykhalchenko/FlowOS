// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-095/ADR-0019 (#4545) — takes the OWNER, not a tenant: this is the surface where a
// practitioner connects their own rail (DEC-094 rule 6), and a platform actor has no tenant.
public sealed record RotatePaymentProviderCredentialCommand(ConnectionOwner Owner, PaymentProvider Provider, string NewPlaintextCredential);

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
        var connection = await _repository.FindAsync(command.Owner, command.Provider, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.provider_not_connected");

        // INV-PAY-012: rotating mid-flight would break signature verification for a callback still in
        // transit (it resolves the credential fresh at verification time). Scoped to THIS provider
        // (#4073): a pending payment under a different provider has no dependency on this one's credential.
        // INV-PAY-012's guard counts PAYMENTS, and a Payment is tenant-owned — so it can only be
        // asked about a studio. A practitioner-owned connection has no pending payments to protect
        // because nothing routes money to one yet: BookingPage still resolves the rail by
        // Slot.TenantId, and changing that is #4544. When #4544 lands this must count by the
        // connection's OWNER instead of returning zero, or a practitioner's credential becomes
        // rotatable mid-flight — the exact hazard this guard exists to prevent.
        var pendingCount = command.Owner.AsStudioTenantId is { } studioTenantId
            ? await _payments.CountByTenantAndProviderAsync(studioTenantId, command.Provider, PaymentStatus.Pending, cancellationToken).ConfigureAwait(false)
            : 0;
        if (pendingCount > 0)
            throw new InvalidOperationException("payment.provider_disconnect_blocked_pending_payments");

        var ciphertext = _encryption.Encrypt(command.NewPlaintextCredential, command.Owner);
        connection.RotateCredential(new ProviderCredential(ciphertext), DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
