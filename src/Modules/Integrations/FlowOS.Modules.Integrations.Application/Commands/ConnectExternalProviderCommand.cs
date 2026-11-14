// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using FlowOS.Modules.Integrations.Domain.OAuth;

namespace FlowOS.Modules.Integrations.Application.Commands;

public sealed record ConnectExternalProviderCommand(
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    string OAuthStateValue,
    string ExternalAccountReference,
    string AccessToken,
    string? RefreshToken,
    DateTimeOffset? AccessTokenExpiresAt,
    Guid ConnectedByUserId,
    DateTimeOffset Now,
    bool UsesAppCalendar = false);

public sealed class ConnectExternalProviderHandler
{
    private readonly IExternalAccountRepository _accounts;
    private readonly ITenantIntegrationRepository _integrations;
    private readonly IOAuthStateStore _stateStore;
    private readonly IIntegrationEventLogger _eventLogger;
    private readonly ICredentialEncryptionService _encryption;

    public ConnectExternalProviderHandler(
        IExternalAccountRepository accounts,
        ITenantIntegrationRepository integrations,
        IOAuthStateStore stateStore,
        IIntegrationEventLogger eventLogger,
        ICredentialEncryptionService encryption)
    {
        _accounts = accounts;
        _integrations = integrations;
        _stateStore = stateStore;
        _eventLogger = eventLogger;
        _encryption = encryption;
    }

    public async Task<ExternalAccount> HandleAsync(ConnectExternalProviderCommand command, CancellationToken cancellationToken)
    {
        var state = await _stateStore.ConsumeAsync(command.OAuthStateValue, cancellationToken).ConfigureAwait(false);
        if (state is null)
        {
            await _eventLogger.LogFailureAsync(command.TenantId, command.Provider, command.Capability,
                IntegrationErrors.OAuthStateInvalid, "OAuth state not found or already consumed.", cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(IntegrationErrors.OAuthStateInvalid);
        }

        if (state.IsExpired(command.Now))
        {
            await _eventLogger.LogFailureAsync(command.TenantId, command.Provider, command.Capability,
                IntegrationErrors.OAuthStateExpired, "OAuth state expired.", cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(IntegrationErrors.OAuthStateExpired);
        }

        var encryptedAccess = _encryption.Encrypt(command.AccessToken, command.TenantId);
        var encryptedRefresh = command.RefreshToken is not null
            ? _encryption.Encrypt(command.RefreshToken, command.TenantId)
            : null;

        var account = ExternalAccount.Connect(
            command.TenantId, command.Provider, command.Capability,
            command.ExternalAccountReference, encryptedAccess, encryptedRefresh,
            command.AccessTokenExpiresAt, command.ConnectedByUserId, command.Now, command.UsesAppCalendar);

        await _accounts.AddAsync(account, cancellationToken).ConfigureAwait(false);
        await _accounts.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The studio's shared calendar (and its Business Profile, #10258): connecting is what turns the integration on (the settings row has no other switch —
        // board Integrations shows «Підключено» / «Відключити» only). Without this row every sync handler returns at
        // once and a disconnect finds nothing to disable (staging 13.11: a connected calendar that received nothing).
        if (command.Provider == ExternalProvider.Google && command.Capability is ExternalCapability.CalendarSync or ExternalCapability.BusinessProfile)
            await ActivateCalendarSyncAsync(command, cancellationToken).ConfigureAwait(false);

        await _eventLogger.LogAsync(
            command.TenantId, command.Provider, command.Capability,
            IntegrationEventTypes.Connected, idempotencyKey: null, errorCode: null,
            detail: null, command.Now, cancellationToken).ConfigureAwait(false);

        return account;
    }

    private async Task ActivateCalendarSyncAsync(ConnectExternalProviderCommand command, CancellationToken cancellationToken)
    {
        var integration = await _integrations
            .FindAsync(command.TenantId, command.Provider, command.Capability, cancellationToken).ConfigureAwait(false);

        if (integration is null)
        {
            integration = TenantIntegration.Create(command.TenantId, command.Provider, command.Capability, command.ConnectedByUserId, command.Now);
            await _integrations.AddAsync(integration, cancellationToken).ConfigureAwait(false);
        }

        if (integration.Status == IntegrationStatus.Degraded)
            integration.MarkRecovered(command.Now);
        else
            integration.Activate(command.Now);

        await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
