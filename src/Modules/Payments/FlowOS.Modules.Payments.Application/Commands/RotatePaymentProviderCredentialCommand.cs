using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record RotatePaymentProviderCredentialCommand(TenantId TenantId, PaymentProvider Provider, string NewPlaintextCredential);

public sealed class RotatePaymentProviderCredentialHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    private readonly ICredentialEncryptionService _encryption;

    public RotatePaymentProviderCredentialHandler(IPaymentProviderConnectionRepository repository, ICredentialEncryptionService encryption)
    {
        _repository = repository;
        _encryption = encryption;
    }

    public async Task HandleAsync(RotatePaymentProviderCredentialCommand command, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(command.TenantId, command.Provider, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.provider_not_connected");

        var ciphertext = _encryption.Encrypt(command.NewPlaintextCredential, command.TenantId);
        connection.RotateCredential(new ProviderCredential(ciphertext), DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
