// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record SeverTeacherEdgeCommand(PlatformActorId TeacherId, PlatformActorId StudentId);

public sealed class SeverTeacherEdgeHandler
{
    private readonly IEdgeRepository _edges;

    public SeverTeacherEdgeHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(SeverTeacherEdgeCommand command, CancellationToken cancellationToken)
    {
        var edge = await _edges.FindTeacherEdgeAsync(command.TeacherId, command.StudentId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("relationships.edge_not_found");

        edge.Sever();
        await _edges.RemoveTeacherEdgeAsync(edge, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
