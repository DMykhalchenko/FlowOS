using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record EstablishStudentStudioEdgeCommand(PlatformActorId StudentId, TenantId StudioId);

public sealed class EstablishStudentStudioEdgeHandler
{
    private readonly IEdgeRepository _edges;

    public EstablishStudentStudioEdgeHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(EstablishStudentStudioEdgeCommand command, CancellationToken cancellationToken)
    {
        var existing = await _edges.FindStudentStudioEdgeAsync(command.StudentId, command.StudioId, cancellationToken).ConfigureAwait(false);
        if (existing is not null) return;

        var edge = StudentStudioEdge.Open(command.StudentId, command.StudioId);
        await _edges.AddStudentStudioEdgeAsync(edge, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
