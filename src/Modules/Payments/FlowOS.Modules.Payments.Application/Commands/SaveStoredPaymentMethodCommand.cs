// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// Token carries the RAW provider token as received from the webhook — the Domain layer never
// persists it in the clear (mirrors ProviderCredential): the handler encrypts it before constructing
// the aggregate, per the security-baseline.md sign-off's "at-rest encryption of ProviderToken" mitigation.
public sealed record SaveStoredPaymentMethodCommand(
    TenantId TenantId,
    PaymentClientId ClientId,
    PaymentProvider Provider,
    ProviderToken Token,
    MaskedCardDisplay Display);

public sealed class SaveStoredPaymentMethodHandler
{
    private readonly IStoredPaymentMethodRepository _repository;
    private readonly ICredentialEncryptionService _encryption;
    private readonly IProviderTokenHasher _hasher;

    public SaveStoredPaymentMethodHandler(
        IStoredPaymentMethodRepository repository, ICredentialEncryptionService encryption, IProviderTokenHasher hasher)
    {
        _repository = repository;
        _encryption = encryption;
        _hasher = hasher;
    }

    // Idempotent — a webhook can retry delivery, and a card token is stable for its lifetime, so
    // resaving the same (tenant, client, provider, token) returns the existing row instead of a
    // duplicate. Matched by TokenHash (deterministic), since the persisted ProviderToken is encrypted
    // (non-deterministic per encryption) and can't be compared by equality.
    public async Task<StoredPaymentMethodDto> HandleAsync(SaveStoredPaymentMethodCommand command, CancellationToken cancellationToken)
    {
        var tokenHash = _hasher.Hash(command.Token.Value);

        var existing = await _repository.FindActiveByTokenHashAsync(
            command.TenantId, command.ClientId, command.Provider, tokenHash, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return StoredPaymentMethodDto.From(existing);

        // A stored payment method is the PAYER's card token, not a provider credential, and it is
        // tenant-scoped in its own right. ConnectionOwner.Studio(tenant) reproduces the pre-#4545 purpose
        // string byte for byte, so every card already saved keeps decrypting (proved by
        // CredentialPurposeCompatibilityTests). It borrows this service; it does not acquire an owner.
        var ciphertext = new ProviderToken(_encryption.Encrypt(command.Token.Value, ConnectionOwner.Studio(command.TenantId)));
        var method = StoredPaymentMethod.Save(
            command.TenantId, command.ClientId, command.Provider, ciphertext, tokenHash, command.Display, DateTimeOffset.UtcNow);

        if (await _repository.TryAddAsync(method, cancellationToken).ConfigureAwait(false))
            return StoredPaymentMethodDto.From(method);

        // Lost the race — a concurrent webhook delivery for the same card committed first.
        var winner = await _repository.FindActiveByTokenHashAsync(
            command.TenantId, command.ClientId, command.Provider, tokenHash, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.StoredMethodNotFound);
        return StoredPaymentMethodDto.From(winner);
    }
}
