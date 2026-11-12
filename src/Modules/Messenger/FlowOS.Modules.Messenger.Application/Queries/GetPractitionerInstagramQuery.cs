// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Ports;

namespace FlowOS.Modules.Messenger.Application.Queries;

public sealed record GetPractitionerInstagramQuery(PlatformActorId ActorId);

/// <summary>A confirmed Instagram account of a person — the @username without the «@», and when it was confirmed.</summary>
public sealed record PractitionerInstagramView(string Username, DateTimeOffset ConnectedAtUtc);

// Meta v2 L1 (#10243) — read by the teacher's own «Instagram» sheet and by /p/{slug} (the confirmed handle): null when nothing is connected.
public sealed class GetPractitionerInstagramHandler
{
    private readonly IPractitionerInstagramConnectionRepository _connections;

    public GetPractitionerInstagramHandler(IPractitionerInstagramConnectionRepository connections) => _connections = connections;

    public async Task<PractitionerInstagramView?> HandleAsync(GetPractitionerInstagramQuery query, CancellationToken cancellationToken)
    {
        var connection = await _connections.FindByActorAsync(query.ActorId, cancellationToken);
        return connection is { IsConnected: true } ? new PractitionerInstagramView(connection.Username, connection.ConnectedAtUtc) : null;
    }
}
