using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;

namespace FlowOS.Modules.Integrations.Application.Commands;

public sealed record RefreshExternalTokenCommand(
    TenantId TenantId,
    ExternalProvider Provider,
    ExternalCapability Capability,
    string NewAccessTokenRef,
    string? NewRefreshTokenRef,
    DateTimeOffset? NewExpiresAt,
    DateTimeOffset Now);

public sealed class RefreshExternalTokenHandler
{
    private readonly IExternalAccountRepository _accounts;
    private readonly IIntegrationEventLogger _eventLogger;

    public RefreshExternalTokenHandler(IExternalAccountRepository accounts, IIntegrationEventLogger eventLogger)
    {
        _accounts = accounts;
        _eventLogger = eventLogger;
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

        account.RefreshToken(command.NewAccessTokenRef, command.NewRefreshTokenRef, command.NewExpiresAt, command.Now);
        await _accounts.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
