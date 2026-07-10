using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record SaveStoredPaymentMethodCommand(
    TenantId TenantId,
    PaymentClientId ClientId,
    PaymentProvider Provider,
    ProviderToken Token,
    MaskedCardDisplay Display);

public sealed class SaveStoredPaymentMethodHandler
{
    private readonly IStoredPaymentMethodRepository _repository;

    public SaveStoredPaymentMethodHandler(IStoredPaymentMethodRepository repository) => _repository = repository;

    // Idempotent — a webhook can retry delivery, and a card token is stable for its lifetime, so
    // resaving the same (tenant, client, provider, token) returns the existing row instead of a duplicate.
    public async Task<StoredPaymentMethodDto> HandleAsync(SaveStoredPaymentMethodCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindActiveByTokenAsync(
            command.TenantId, command.ClientId, command.Provider, command.Token, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return StoredPaymentMethodDto.From(existing);

        var method = StoredPaymentMethod.Save(
            command.TenantId, command.ClientId, command.Provider, command.Token, command.Display, DateTimeOffset.UtcNow);

        if (await _repository.TryAddAsync(method, cancellationToken).ConfigureAwait(false))
            return StoredPaymentMethodDto.From(method);

        // Lost the race — a concurrent webhook delivery for the same card committed first.
        var winner = await _repository.FindActiveByTokenAsync(
            command.TenantId, command.ClientId, command.Provider, command.Token, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.StoredMethodNotFound);
        return StoredPaymentMethodDto.From(winner);
    }
}
