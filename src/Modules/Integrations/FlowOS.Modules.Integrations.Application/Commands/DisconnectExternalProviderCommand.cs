// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.Commands;

public sealed record DisconnectExternalProviderCommand(
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    DateTimeOffset Now);

public sealed class DisconnectExternalProviderHandler
{
    private readonly IExternalAccountRepository _accounts;
    private readonly IIntegrationEventLogger _eventLogger;

    public DisconnectExternalProviderHandler(IExternalAccountRepository accounts, IIntegrationEventLogger eventLogger)
    {
        _accounts = accounts;
        _eventLogger = eventLogger;
    }

    public async Task HandleAsync(DisconnectExternalProviderCommand command, CancellationToken cancellationToken)
    {
        var account = await _accounts.FindConnectedAsync(
            command.TenantId, command.Provider, command.Capability, cancellationToken).ConfigureAwait(false);

        if (account is null) return;

        account.Disconnect(command.Now);
        await _accounts.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await _eventLogger.LogAsync(
            command.TenantId, command.Provider, command.Capability,
            IntegrationEventTypes.Disconnected, idempotencyKey: null, errorCode: null,
            detail: null, command.Now, cancellationToken).ConfigureAwait(false);
    }
}
