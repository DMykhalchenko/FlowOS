using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record SeverStudentStudioEdgeCommand(PlatformActorId StudentId, TenantId StudioId);

public sealed class SeverStudentStudioEdgeHandler
{
    private readonly IEdgeRepository _edges;

    public SeverStudentStudioEdgeHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(SeverStudentStudioEdgeCommand command, CancellationToken cancellationToken)
    {
        var edge = await _edges.FindStudentStudioEdgeAsync(command.StudentId, command.StudioId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("relationships.edge_not_found");

        edge.Sever();
        await _edges.RemoveStudentStudioEdgeAsync(edge, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
