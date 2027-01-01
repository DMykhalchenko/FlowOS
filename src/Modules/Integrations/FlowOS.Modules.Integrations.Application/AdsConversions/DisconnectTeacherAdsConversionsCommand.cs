// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

public sealed record DisconnectTeacherAdsConversionsCommand(PlatformActorId ActorId, DateTimeOffset Now);

public sealed class DisconnectTeacherAdsConversionsHandler
{
    private readonly IAdsConversionConnectionRepository _connections;

    public DisconnectTeacherAdsConversionsHandler(IAdsConversionConnectionRepository connections) => _connections = connections;

    // Idempotent, as for a space.
    public async Task HandleAsync(DisconnectTeacherAdsConversionsCommand command, CancellationToken cancellationToken)
    {
        if (await _connections.FindForTeacherAsync(command.ActorId, cancellationToken).ConfigureAwait(false) is not { } connection)
            return;

        connection.Disconnect(command.Now);
        if (!await _connections.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.AdsConversions.ChangedMeanwhile);
    }
}
