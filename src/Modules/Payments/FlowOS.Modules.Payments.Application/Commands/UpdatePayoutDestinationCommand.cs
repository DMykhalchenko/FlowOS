// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-095/ADR-0019 (#4545) — takes the OWNER, not a tenant: this is the surface where a
// practitioner connects their own rail (DEC-094 rule 6), and a platform actor has no tenant.
public sealed record UpdatePayoutDestinationCommand(ConnectionOwner Owner, PaymentProvider Provider, PayoutDestination PayoutDestination);

public sealed class UpdatePayoutDestinationHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    public UpdatePayoutDestinationHandler(IPaymentProviderConnectionRepository repository) => _repository = repository;

    public async Task HandleAsync(UpdatePayoutDestinationCommand command, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(command.Owner, command.Provider, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.provider_not_connected");

        connection.SetPayoutDestination(command.PayoutDestination, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
