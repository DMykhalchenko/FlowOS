// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record UnblockFollowerCommand(PlatformActorId BlockerId, PlatformActorId BlockedId);

public sealed class UnblockFollowerHandler
{
    private readonly IEdgeRepository _edges;

    public UnblockFollowerHandler(IEdgeRepository edges) => _edges = edges;

    // Idempotent: unblocking when no block exists is a no-op.
    public async Task HandleAsync(UnblockFollowerCommand command, CancellationToken cancellationToken)
    {
        var block = await _edges.FindFollowBlockAsync(command.BlockerId, command.BlockedId, cancellationToken).ConfigureAwait(false);
        if (block is null) return;

        block.Lift();
        await _edges.RemoveFollowBlockAsync(block, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
