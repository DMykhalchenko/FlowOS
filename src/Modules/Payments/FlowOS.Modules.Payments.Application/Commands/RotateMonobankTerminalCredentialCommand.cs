// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #6427/DEC-151 point 8 — the MonobankTerminal counterpart to ConnectMonobankTerminalCommand: rotation
// re-verifies the NEW token the same way, before it replaces the old credential.
public sealed record RotateMonobankTerminalCredentialCommand(ConnectionOwner Owner, string MerchantToken);

public sealed class RotateMonobankTerminalCredentialHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    private readonly ICredentialEncryptionService _encryption;
    private readonly IMonobankTerminalCredentialVerifier _verifier;
    private readonly IPaymentRepository _payments;

    public RotateMonobankTerminalCredentialHandler(
        IPaymentProviderConnectionRepository repository, ICredentialEncryptionService encryption,
        IMonobankTerminalCredentialVerifier verifier, IPaymentRepository payments)
    {
        _repository = repository;
        _encryption = encryption;
        _verifier = verifier;
        _payments = payments;
    }

    public async Task HandleAsync(RotateMonobankTerminalCredentialCommand command, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(command.Owner, PaymentProvider.MonobankTerminal, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.provider_not_connected");

        // Same INV-PAY-012/#4601 guard as RotatePaymentProviderCredentialHandler's generic path — duplicated
        // rather than shared because that handler's PlaintextCredential is opaque and cannot call
        // terminal/list on the caller's behalf, but the guard itself must stay identical.
        var pendingCount = await _payments
            .CountBlockingPendingForPayeeAsync(
                command.Owner, PaymentProvider.MonobankTerminal, connection.LastVerifiedAt is not null, cancellationToken)
            .ConfigureAwait(false);
        if (pendingCount > 0)
            throw new InvalidOperationException("payment.provider_disconnect_blocked_pending_payments");

        var terminalId = await _verifier.ResolveTerminalIdAsync(command.MerchantToken, cancellationToken).ConfigureAwait(false);
        var credential = MonobankTerminalCredential.Create(command.MerchantToken, terminalId);
        var ciphertext = _encryption.Encrypt(credential.Encode(), command.Owner);
        var now = DateTimeOffset.UtcNow;

        connection.RotateCredential(new ProviderCredential(ciphertext), now);
        // terminal/list succeeding against the NEW token is what proves it, same reasoning as Connect.
        connection.MarkVerified(now);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
