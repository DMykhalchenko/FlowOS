// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #6427/DEC-151 point 8 — MonobankTerminal's OWN connect command, not the generic ConnectPaymentProviderCommand:
// the terminal id is no longer a caller-supplied part of the credential, it comes back from monobank's own
// terminal/list, so this command takes the merchant token alone.
public sealed record ConnectMonobankTerminalCommand(ConnectionOwner Owner, string MerchantToken, Guid ConnectedByUserId);

public sealed class ConnectMonobankTerminalHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    private readonly ICredentialEncryptionService _encryption;
    private readonly IMonobankTerminalCredentialVerifier _verifier;

    public ConnectMonobankTerminalHandler(
        IPaymentProviderConnectionRepository repository, ICredentialEncryptionService encryption, IMonobankTerminalCredentialVerifier verifier)
    {
        _repository = repository;
        _encryption = encryption;
        _verifier = verifier;
    }

    public async Task HandleAsync(ConnectMonobankTerminalCommand command, CancellationToken cancellationToken)
    {
        // Verify BEFORE encrypting anything: a token monobank refuses at the door must never reach the
        // credential store, matching #4601's own reasoning for why a never-accepted credential is treated
        // differently from one that has.
        var terminalId = await _verifier.ResolveTerminalIdAsync(command.MerchantToken, cancellationToken).ConfigureAwait(false);
        var credential = MonobankTerminalCredential.Create(command.MerchantToken, terminalId);
        var ciphertext = _encryption.Encrypt(credential.Encode(), command.Owner);
        var providerCredential = new ProviderCredential(ciphertext);
        var now = DateTimeOffset.UtcNow;

        var existing = await _repository.FindAsync(command.Owner, PaymentProvider.MonobankTerminal, cancellationToken).ConfigureAwait(false);
        PaymentProviderConnection connection;
        if (existing is null)
        {
            connection = PaymentProviderConnection.Connect(
                command.Owner, PaymentProvider.MonobankTerminal, providerCredential, null, command.ConnectedByUserId, now);
            await _repository.AddAsync(connection, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            // No payout carried across a reconnect, same contract as the generic Connect path: the UI's
            // Connect click never supplies one (it is set afterward, through its own editor).
            existing.Reconnect(providerCredential, null, command.ConnectedByUserId, now);
            connection = existing;
        }

        // The terminal/list call above IS the provider proving it took this token — the same bar
        // PaymentProviderConnection.MarkVerified's own doc comment sets ("a provider API call that
        // succeeded with the tenant's token") — so a connect stamps it immediately rather than waiting for
        // the first real charge (#3388/#4601, generalized to connect time here).
        connection.MarkVerified(now);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
