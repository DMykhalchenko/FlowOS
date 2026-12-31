// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

public sealed record DisconnectSpaceAdsConversionsCommand(TenantId TenantId, PlatformActorId ActorId, DateTimeOffset Now);

public sealed class DisconnectSpaceAdsConversionsHandler
{
    private readonly IAdsConversionConnectionRepository _connections;
    private readonly ISpaceAuthority _authority;

    public DisconnectSpaceAdsConversionsHandler(IAdsConversionConnectionRepository connections, ISpaceAuthority authority)
    {
        _connections = connections;
        _authority = authority;
    }

    // Idempotent: a space that is not connected ends in the state it asked for.
    public async Task HandleAsync(DisconnectSpaceAdsConversionsCommand command, CancellationToken cancellationToken)
    {
        if (!await _authority.IsOwnerOrAdminAsync(command.ActorId, command.TenantId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.AdsConversions.NotAllowed);

        if (await _connections.FindForSpaceAsync(command.TenantId, cancellationToken).ConfigureAwait(false) is not { } connection)
            return;

        connection.Disconnect(command.Now);
        if (!await _connections.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.AdsConversions.ChangedMeanwhile);
    }
}
