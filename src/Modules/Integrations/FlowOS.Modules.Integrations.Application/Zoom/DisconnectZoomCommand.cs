// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Application.Zoom;

public sealed record DisconnectZoomCommand(PlatformActorId ActorId, DateTimeOffset Now);

public sealed class DisconnectZoomHandler
{
    private readonly IZoomConnectionRepository _connections;

    public DisconnectZoomHandler(IZoomConnectionRepository connections) => _connections = connections;

    // Idempotent: a person with no connection, or an already disconnected one, ends in the state they asked for.
    public async Task HandleAsync(DisconnectZoomCommand command, CancellationToken cancellationToken)
    {
        var connection = await _connections.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (connection is null)
            return;

        connection.Disconnect(command.Now);
        await _connections.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
