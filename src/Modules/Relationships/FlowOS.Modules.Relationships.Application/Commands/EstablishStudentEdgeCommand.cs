using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record EstablishStudentEdgeCommand(PlatformActorId StudentId, PlatformActorId TeacherId);

public sealed class EstablishStudentEdgeHandler
{
    private readonly IEdgeRepository _edges;

    public EstablishStudentEdgeHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(EstablishStudentEdgeCommand command, CancellationToken cancellationToken)
    {
        var existing = await _edges.FindStudentEdgeAsync(command.StudentId, command.TeacherId, cancellationToken).ConfigureAwait(false);
        if (existing is not null) return;

        var edge = StudentTeacherEdge.Open(command.StudentId, command.TeacherId);
        await _edges.AddStudentEdgeAsync(edge, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
