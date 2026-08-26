// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-095/ADR-0019 (#4545) — takes the OWNER, not a tenant: this is the surface where a
// practitioner connects their own rail (DEC-094 rule 6), and a platform actor has no tenant.
public sealed record ConnectPaymentProviderCommand(
    ConnectionOwner Owner, PaymentProvider Provider, string PlaintextCredential,
    PayoutDestination? PayoutDestination, Guid ConnectedByUserId);

public sealed class ConnectPaymentProviderHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    private readonly ICredentialEncryptionService _encryption;

    public ConnectPaymentProviderHandler(IPaymentProviderConnectionRepository repository, ICredentialEncryptionService encryption)
    {
        _repository = repository;
        _encryption = encryption;
    }

    public async Task HandleAsync(ConnectPaymentProviderCommand command, CancellationToken cancellationToken)
    {
        var ciphertext = _encryption.Encrypt(command.PlaintextCredential, command.Owner);
        var credential = new ProviderCredential(ciphertext);
        var now = DateTimeOffset.UtcNow;

        var existing = await _repository.FindAsync(command.Owner, command.Provider, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            var connection = PaymentProviderConnection.Connect(
                command.Owner, command.Provider, credential, command.PayoutDestination, command.ConnectedByUserId, now);
            await _repository.AddAsync(connection, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            existing.Reconnect(credential, command.PayoutDestination, command.ConnectedByUserId, now);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
