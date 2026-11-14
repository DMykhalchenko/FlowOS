// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Modules.Integrations.Application.Zoom;

public sealed record GetZoomConnectionQuery(PlatformActorId ActorId);

// Never carries a token. Status is how Settings tells «connected» from «reconnect» (Revoked) from «not connected».
public sealed record ZoomConnectionView(ZoomConnectionStatus Status, ZoomPlan? Plan);

public sealed class GetZoomConnectionHandler
{
    private readonly IZoomConnectionRepository _connections;

    public GetZoomConnectionHandler(IZoomConnectionRepository connections) => _connections = connections;

    public async Task<ZoomConnectionView> HandleAsync(GetZoomConnectionQuery query, CancellationToken cancellationToken)
    {
        var connection = await _connections.FindByActorAsync(query.ActorId, cancellationToken).ConfigureAwait(false);
        return connection is null
            ? new ZoomConnectionView(ZoomConnectionStatus.Disconnected, null)
            : new ZoomConnectionView(connection.Status, connection.IsConnected ? connection.Plan : null);
    }
}
