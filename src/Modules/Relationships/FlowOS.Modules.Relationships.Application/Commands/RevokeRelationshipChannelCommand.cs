// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

// Student revokes the teacher's inbound channel-right (RES-009 privacy keystone).
// The edge record is removed; RelationshipChannelRevoked stops notification delivery.
public sealed record RevokeRelationshipChannelCommand(PlatformActorId StudentId, PlatformActorId TeacherId);

public sealed class RevokeRelationshipChannelHandler
{
    private readonly IEdgeRepository _edges;

    public RevokeRelationshipChannelHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(RevokeRelationshipChannelCommand command, CancellationToken cancellationToken)
    {
        var edge = await _edges.FindTeacherEdgeAsync(command.TeacherId, command.StudentId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("relationships.edge_not_found");

        edge.RevokeChannel();
        await _edges.RemoveTeacherEdgeAsync(edge, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
