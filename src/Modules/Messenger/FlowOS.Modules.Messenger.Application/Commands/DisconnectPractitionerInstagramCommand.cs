// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Ports;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record DisconnectPractitionerInstagramCommand(PlatformActorId ActorId);

public sealed class DisconnectPractitionerInstagramHandler
{
    private readonly IPractitionerInstagramConnectionRepository _connections;
    private readonly TimeProvider _clock;

    public DisconnectPractitionerInstagramHandler(IPractitionerInstagramConnectionRepository connections, TimeProvider clock)
    {
        _connections = connections;
        _clock = clock;
    }

    /// <summary>False when the person has nothing connected.</summary>
    public async Task<bool> HandleAsync(DisconnectPractitionerInstagramCommand command, CancellationToken cancellationToken)
    {
        var connection = await _connections.FindByActorAsync(command.ActorId, cancellationToken);
        if (connection is not { IsConnected: true })
            return false;

        connection.Disconnect(_clock.GetUtcNow());
        await _connections.SaveChangesAsync(cancellationToken);
        return true;
    }
}
