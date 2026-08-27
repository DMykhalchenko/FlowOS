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
        // #4544 — counted by the connection's OWNER, closing the hole #4545 pinned: money now routes to a
        // practitioner's rail, so "no pending payments because a Payment cannot belong to a practitioner"
        // stopped being true the moment a booking could settle to one.
        // #4601 — and only rows that could BE in flight. While the provider has never accepted this
        // credential (LastVerifiedAt null), a LiqPay attempt it rejected at the door is indistinguishable
        // from an abandoned one and carried no money either way, so it must not hold the lock on the very
        // action that fixes the credential. The guard re-arms the moment the provider proves it took
        // anything — MarkVerified stamps that, and rotation clears it again.
        var pendingCount = await _payments
            .CountBlockingPendingForPayeeAsync(
                command.Owner, command.Provider, connection.LastVerifiedAt is not null, cancellationToken)
            .ConfigureAwait(false);
        if (pendingCount > 0)
            throw new InvalidOperationException("payment.provider_disconnect_blocked_pending_payments");

        var ciphertext = _encryption.Encrypt(command.NewPlaintextCredential, command.Owner);
        connection.RotateCredential(new ProviderCredential(ciphertext), DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
