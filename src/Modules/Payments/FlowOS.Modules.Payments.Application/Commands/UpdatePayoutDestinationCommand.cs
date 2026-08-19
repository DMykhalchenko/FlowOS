// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record UpdatePayoutDestinationCommand(TenantId TenantId, PaymentProvider Provider, PayoutDestination PayoutDestination);

public sealed class UpdatePayoutDestinationHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    public UpdatePayoutDestinationHandler(IPaymentProviderConnectionRepository repository) => _repository = repository;

    public async Task HandleAsync(UpdatePayoutDestinationCommand command, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(command.TenantId, command.Provider, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.provider_not_connected");

        connection.SetPayoutDestination(command.PayoutDestination, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
