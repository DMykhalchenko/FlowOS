// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record UnfollowActorCommand(PlatformActorId FollowerId, PlatformActorId FollowedId);

public sealed class UnfollowActorHandler
{
    private readonly IEdgeRepository _edges;

    private readonly TimeProvider _clock;

    public UnfollowActorHandler(IEdgeRepository edges, TimeProvider clock)
    {
        _edges = edges;
        _clock = clock;
    }

    // Idempotent: unfollowing when not following is a no-op (TRC-FOLLOW-001 §6).
    public async Task HandleAsync(UnfollowActorCommand command, CancellationToken cancellationToken)
    {
        var edge = await _edges.FindFollowAsync(command.FollowerId, FollowedRef.ForActor(command.FollowedId), cancellationToken).ConfigureAwait(false);
        if (edge is null) return;

        edge.Sever();
        await _edges.RemoveFollowAsync(edge, cancellationToken).ConfigureAwait(false);
        // Both are saved together: an edge never goes without the refusal being kept.
        if (await _edges.FindFollowRefusalAsync(command.FollowerId, command.FollowedId, cancellationToken).ConfigureAwait(false) is null)
            await _edges.AddFollowRefusalAsync(new FollowRefusal(command.FollowerId, command.FollowedId, _clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
