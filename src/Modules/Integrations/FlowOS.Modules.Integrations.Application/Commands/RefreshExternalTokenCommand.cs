// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;

namespace FlowOS.Modules.Integrations.Application.Commands;

public sealed record RefreshExternalTokenCommand(
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    string NewAccessToken,
    string? NewRefreshToken,
    DateTimeOffset? NewExpiresAt,
    DateTimeOffset Now);

public sealed class RefreshExternalTokenHandler
{
    private readonly IExternalAccountRepository _accounts;
    private readonly IIntegrationEventLogger _eventLogger;
    private readonly ICredentialEncryptionService _encryption;

    public RefreshExternalTokenHandler(
        IExternalAccountRepository accounts,
        IIntegrationEventLogger eventLogger,
        ICredentialEncryptionService encryption)
    {
        _accounts = accounts;
        _eventLogger = eventLogger;
        _encryption = encryption;
    }

    public async Task HandleAsync(RefreshExternalTokenCommand command, CancellationToken cancellationToken)
    {
        var account = await _accounts.FindConnectedAsync(
            command.TenantId, command.Provider, command.Capability, cancellationToken).ConfigureAwait(false);

        if (account is null)
        {
            await _eventLogger.LogFailureAsync(command.TenantId, command.Provider, command.Capability,
                IntegrationErrors.AccountNotConnected, "No connected account found for token refresh.", cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(IntegrationErrors.AccountNotConnected);
        }

        var encryptedAccess = _encryption.Encrypt(command.NewAccessToken, command.TenantId);
        var encryptedRefresh = command.NewRefreshToken is not null
            ? _encryption.Encrypt(command.NewRefreshToken, command.TenantId)
            : null;

        account.RefreshToken(encryptedAccess, encryptedRefresh, command.NewExpiresAt, command.Now);
        await _accounts.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await _eventLogger.LogAsync(
            command.TenantId, command.Provider, command.Capability,
            IntegrationEventTypes.TokenRefreshed, idempotencyKey: null, errorCode: null,
            detail: null, command.Now, cancellationToken).ConfigureAwait(false);
    }
}
