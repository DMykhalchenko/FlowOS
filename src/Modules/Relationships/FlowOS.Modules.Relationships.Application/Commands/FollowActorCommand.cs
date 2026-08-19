// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record FollowActorCommand(PlatformActorId FollowerId, PlatformActorId FollowedId);

public sealed class FollowActorHandler
{
    private readonly IEdgeRepository _edges;

    public FollowActorHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(FollowActorCommand command, CancellationToken cancellationToken)
    {
        var existing = await _edges.FindFollowAsync(command.FollowerId, FollowedRef.ForActor(command.FollowedId), cancellationToken).ConfigureAwait(false);
        if (existing is not null) return;

        var edge = FollowEdge.Open(command.FollowerId, FollowedRef.ForActor(command.FollowedId));
        await _edges.AddFollowAsync(edge, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
