// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record UnfollowActorCommand(PlatformActorId FollowerId, PlatformActorId FollowedId);

public sealed class UnfollowActorHandler
{
    private readonly IEdgeRepository _edges;

    public UnfollowActorHandler(IEdgeRepository edges) => _edges = edges;

    // Idempotent: unfollowing when not following is a no-op (TRC-FOLLOW-001 §6).
    public async Task HandleAsync(UnfollowActorCommand command, CancellationToken cancellationToken)
    {
        var edge = await _edges.FindFollowAsync(command.FollowerId, FollowedRef.ForActor(command.FollowedId), cancellationToken).ConfigureAwait(false);
        if (edge is null) return;

        edge.Sever();
        await _edges.RemoveFollowAsync(edge, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
