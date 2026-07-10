using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record DisconnectPaymentProviderCommand(TenantId TenantId, PaymentProvider Provider, string? ReasonCode = null);

public sealed class DisconnectPaymentProviderHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    public DisconnectPaymentProviderHandler(IPaymentProviderConnectionRepository repository) => _repository = repository;

    public async Task HandleAsync(DisconnectPaymentProviderCommand command, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(command.TenantId, command.Provider, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.provider_not_connected");

        connection.Disconnect(DateTimeOffset.UtcNow, command.ReasonCode);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
