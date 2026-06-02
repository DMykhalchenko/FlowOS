using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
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
    string AccessTokenRef,
    string? RefreshTokenRef,
    DateTimeOffset? AccessTokenExpiresAt,
    Guid ConnectedByUserId,
    DateTimeOffset Now);

public sealed class ConnectExternalProviderHandler
{
    private readonly IExternalAccountRepository _accounts;
    private readonly IOAuthStateStore _stateStore;
    private readonly IIntegrationEventLogger _eventLogger;

    public ConnectExternalProviderHandler(
        IExternalAccountRepository accounts,
        IOAuthStateStore stateStore,
        IIntegrationEventLogger eventLogger)
    {
        _accounts = accounts;
        _stateStore = stateStore;
        _eventLogger = eventLogger;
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

        var account = ExternalAccount.Connect(
            command.TenantId, command.Provider, command.Capability,
            command.ExternalAccountReference, command.AccessTokenRef, command.RefreshTokenRef,
            command.AccessTokenExpiresAt, command.ConnectedByUserId, command.Now);

        await _accounts.AddAsync(account, cancellationToken).ConfigureAwait(false);
        await _accounts.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return account;
    }
}
