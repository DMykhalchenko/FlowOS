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

    public DisconnectExternalProviderHandler(IExternalAccountRepository accounts) => _accounts = accounts;

    public async Task HandleAsync(DisconnectExternalProviderCommand command, CancellationToken cancellationToken)
    {
        var account = await _accounts.FindConnectedAsync(
            command.TenantId, command.Provider, command.Capability, cancellationToken).ConfigureAwait(false);

        if (account is null) return;

        account.Disconnect(command.Now);
        await _accounts.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
