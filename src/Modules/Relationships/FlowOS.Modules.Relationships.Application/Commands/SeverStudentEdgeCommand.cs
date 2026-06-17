using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record SeverStudentEdgeCommand(PlatformActorId StudentId, PlatformActorId TeacherId);

public sealed class SeverStudentEdgeHandler
{
    private readonly IEdgeRepository _edges;

    public SeverStudentEdgeHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(SeverStudentEdgeCommand command, CancellationToken cancellationToken)
    {
        var edge = await _edges.FindStudentEdgeAsync(command.StudentId, command.TeacherId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("relationships.edge_not_found");

        edge.Sever();
        await _edges.RemoveStudentEdgeAsync(edge, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
