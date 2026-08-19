// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record BlockFollowerCommand(PlatformActorId BlockerId, PlatformActorId BlockedId);

public sealed class BlockFollowerHandler
{
    private readonly IEdgeRepository _edges;

    public BlockFollowerHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(BlockFollowerCommand command, CancellationToken cancellationToken)
    {
        var existing = await _edges.FindFollowBlockAsync(command.BlockerId, command.BlockedId, cancellationToken).ConfigureAwait(false);
        if (existing is not null) return;

        var block = FollowBlock.Open(command.BlockerId, command.BlockedId);
        await _edges.AddFollowBlockAsync(block, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
