// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record FollowActorCommand(PlatformActorId FollowerId, PlatformActorId FollowedId, bool LeftOn = false);

public sealed class FollowActorHandler
{
    private readonly IEdgeRepository _edges;

    public FollowActorHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(FollowActorCommand command, CancellationToken cancellationToken)
    {
        var existing = await _edges.FindFollowAsync(command.FollowerId, FollowedRef.ForActor(command.FollowedId), cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            if (existing.LeftOn && !command.LeftOn)
            {
                existing.ConfirmByFollower();
                await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        // #4907 — the block is the followed actor's safety valve; a blocked actor must not be able to
        // re-establish the very edge the block exists to stop. Blocker is the FOLLOWED actor here, blocked
        // is the would-be FOLLOWER — the same direction FollowBlock.Open uses.
        var block = await _edges.FindFollowBlockAsync(command.FollowedId, command.FollowerId, cancellationToken).ConfigureAwait(false);
        if (block is not null)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.FollowBlocked);

        // DEC-457 — a person who stopped following is not followed again by a switch they did not touch.
        if (await _edges.FindFollowRefusalAsync(command.FollowerId, command.FollowedId, cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            if (command.LeftOn) return;
            await _edges.RemoveFollowRefusalAsync(refusal, cancellationToken).ConfigureAwait(false);
        }

        var edge = FollowEdge.Open(command.FollowerId, FollowedRef.ForActor(command.FollowedId), command.LeftOn);
        await _edges.AddFollowAsync(edge, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
